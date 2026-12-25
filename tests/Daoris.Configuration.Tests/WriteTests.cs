using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class WriteTests
{
    const string Machine = $"{Scope.Folder}/machine.json", Grants = $"{Scope.Folder}/machine.grants.json";
    const string Before = """{ "version": 1, "roles": { "before": {} } }""", After = """{ "version": 1, "roles": { "after": {} } }""";

    /// <summary>The machine's door `k`, asked, and the builder's grant of it.</summary>
    const string Asking = """{ "version": 1, "roles": { "builder": {} }, "doors": { "k": { "kind": "act.k@1", "is": "mcp" } }, "defaults": { "doors": { "k": "ask" } } }""",
        Granted = """{ "version": 1, "roles": { "builder": { "doors": { "k": { "kind": "act.k@1", "is": "mcp" } } } } }""";

    [Fact]
    public async Task An_overridden_variable_shows_the_same_winner_in_settings_as_at_launch()
    {
        const string workspace = "settings/workspaces/w.json";
        await using var rig = await Rig.WithSettings(
            (Machine, """{"version":1,"defaults":{"env":{"Path":"/wide","OLD":"gone"}}}"""),
            (workspace, """{"version":1,"defaults":{"env":{"PATH":"/narrow","old":false}}}"""));
        var read = ScopeReading.FromBody((await rig.Served(ReadScope, "scope=workspaces/w")).Body);
        var prior = read.Settings.Single(s => s.Key == "defaults.env.Path");
        Assert.Equal(("/narrow", workspace), (prior.Effective.Value, prior.Effective.File));
        var removed = read.Settings.Single(s => s.Key == "defaults.env.OLD");
        Assert.Equal(Contribution.Removes, removed.Declarations.Last().Effect);
    }

    [Fact]
    public async Task A_room_can_choose_a_workspace_with_only_grants_and_distinguishes_a_stale_grant_from_an_override()
    {
        await using var rig = await Rig.WithSettings((Machine, Asking), ("settings/workspaces/w.grants.json", Granted),
            ("settings/rooms/w/r.grants.json", Granted.Replace("mcp", "tool")));
        var room = ScopeReading.FromBody((await rig.Served(ReadScope, "scope=rooms/r")).Body);
        var workspace = Assert.Single(room.Workspaces);
        Assert.Equal("w", workspace);
        var read = ScopeReading.FromBody((await rig.Served(ReadScope, $"scope=rooms/r workspace={workspace}")).Body);
        var door = read.Settings.Single(s => s.Key == "roles.builder.doors.k");
        Assert.Equal("allow", door.Effective.Value);
        Assert.Equal("settings/workspaces/w.grants.json", door.Effective.File);
        Assert.Equal([Contribution.Overridden, Contribution.Sets, Contribution.Ignored], door.Declarations.Select(d => d.Effect));
    }

    [Fact]
    public async Task A_repeated_queue_declaration_contributes_to_the_union_even_when_a_role_stops_serving_it()
    {
        const string both = """{"version":1,"queues":{"job":"job.run@1"},"defaults":{"queues":{"job":true}}}""";
        await using var rig = await Rig.WithSettings((Machine, both), ("settings/workspaces/w.json", both.Replace("true", "false")));
        var read = ScopeReading.FromBody((await rig.Served(ReadScope, "scope=workspaces/w")).Body);
        var queue = read.Settings.Single(s => s.Key == "queues.job");
        Assert.Equal([Contribution.Adds, Contribution.Adds], queue.Declarations.Select(d => d.Effect));
        var serving = read.Settings.Single(s => s.Key == "defaults.queues.job");
        Assert.Equal([Contribution.Overridden, Contribution.Removes], serving.Declarations.Select(d => d.Effect));
    }

    [Fact]
    public async Task Reading_after_rejection_pairs_the_disk_hash_with_the_bad_text_and_keeps_the_good_source_until_repaired()
    {
        const string good = """{"version":1,"general":{"notifications":false}}""";
        await using var rig = await Rig.WithSettings((Machine, good));
        const string bad = """{"version":1,"general":{"notifications":"sometimes"}}""";
        await rig.Edit(Machine, bad);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        var result = await rig.Served("config.read@1", "scope=machine");
        var data = JsonNode.Parse(result.Body)!;
        Assert.Equal(bad, (string?)data["text"]);
        Assert.Equal(Rig.Sha(bad), (string?)data["hash"]);
        Assert.Equal(Rig.Sha(good), (string?)data["activeHash"]);
        Assert.False((bool)data["general"]!["notifications"]!);
        Assert.Contains("general.notifications", (string?)data["problems"]![Machine]);
        await rig.Edit(Machine, good);
        Assert.Equal(Changed, (await rig.Told()).Kind);
        Assert.Empty(JsonNode.Parse((await rig.Served("config.read@1", "scope=machine")).Body)!["problems"]!.AsObject());
    }

    [Fact]
    public async Task Read_and_write_agree_on_scope_names_and_general_is_personal()
    {
        await using var rig = await Rig.WithSettings();
        Assert.Equal(Refused, (await rig.Served("config.read@1", "scope=unknown")).Kind);
        const string text = """{"version":1,"general":{"language":"zh-Hans","layout":"wide","notifications":false}}""";
        Assert.Equal(Refused, (await rig.Served(Write, "scope=rooms/m", text)).Kind);
        Assert.Equal(Written, (await rig.Served(Write, "scope=machine", text)).Kind);
        Assert.Equal(text, (string?)JsonNode.Parse((await rig.Served("config.read@1", "scope=machine")).Body)!["text"]);
    }

    [Theory]
    [InlineData("""{"account":"day"}""", "an account needs its provider")]
    [InlineData("""{"provider":"p","account":"day"}""", "no account ready for p")]
    public async Task Explain_keeps_the_pin_and_says_why_prepare_would_refuse_it(string cast, string why)
    {
        await using var rig = await Rig.WithSettings((Machine, $$"""
            { "version": 1, "roles": { "builder": {} }, "defaults": { "cast": {{cast}} }, "accounts": { "p": [{ "name": "night", "env": {} }] } }
            """));
        var explained = await rig.Served(Explain, "role=builder");
        var prepared = await rig.Served(Prepare, "session=s attempt=1 role=builder");
        Assert.Equal((Explained, Refused), (explained.Kind, prepared.Kind));
        Assert.Contains(why, prepared.Text);
        var body = JsonNode.Parse(explained.Body)!;
        Assert.Equal("day", body["cast"]!["account"]!.GetValue<string>());
        Assert.Equal(why, body["refusal"]?.GetValue<string>());
        Assert.Empty(rig.Opened());
    }

    [Theory]
    [InlineData("HOME")]
    [InlineData("home")]
    public async Task Explain_and_prepare_resolve_a_roles_pin_and_replace_each_limit_list_at_its_own_scope(string ordinary)
    {
        const string workspace = "settings/workspaces/w.json";
        const string next = """[{"provider":"q","model":"small","effort":"high","account":"b"},{"provider":"r"}]""";
        await using var rig = await Rig.WithSettings((Machine, """
            { "version": 1, "accounts": { "p": [{"name":"first","env":{}},{"name":"mine","env":{"HOME":"/mine"}}] },
              "defaults": { "cast": { "provider": "p", "next": [{"provider":"old"}] }, "onLimit": ["stop"] } }
            """), (workspace, $$"""
            { "version": 1, "defaults": { "cast": { "next": {{next}} }, "onLimit": ["account"] },
              "roles": { "builder": { "cast": { "account": "mine" }, "onLimit": ["agent","wait"], "env": { "{{ordinary}}": "/ordinary" } } } }
            """));
        const string at = "role=builder workspace=w";
        var explained = Given.FromBody((await rig.Served(Explain, at)).Body);
        var prepared = JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 " + at)).Body)!;
        Assert.Equal(new Origin(workspace, "roles.builder.onLimit"), explained.Origins!["onLimit"]);
        Assert.Equal(new Origin(workspace, "defaults.cast.next"), explained.Origins["cast.next"]);
        Assert.Equal(new Origin(workspace, "roles.builder.cast.account"), explained.Origins["cast.account"]);
        Assert.Equal(KeyValuePair.Create("HOME", "/mine"), Assert.Single(explained.Env));
        var origin = Assert.Single(explained.Origins, o => o.Key.StartsWith("env.", StringComparison.Ordinal));
        Assert.Equal(KeyValuePair.Create("env.HOME", new Origin(Machine, "accounts.p[1].env.HOME")), origin);
        Assert.Equal(explained.GivenHash, prepared["givenHash"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(next), prepared["next"]));
        Assert.Equal("""["agent","wait"]""", prepared["onLimit"]!.ToJsonString());
        Assert.True(prepared["pinned"]!.GetValue<bool>());
        Assert.Equal(Value.Of("mine"), Assert.Single(rig.Opened()).Attrs["account"]);
    }

    [Theory]
    [InlineData("machine", After, false, Verdict.Admitted)]
    [InlineData("machine", After, true, Verdict.Admitted)]
    [InlineData("machine.grants", """{ "version": 1 }""", false, Verdict.Held)]
    public async Task A_write_replacing_the_hash_explain_gives_lands_reloads_with_its_cause_kept_while_a_held_file_refuses_the_read_and_judges_the_next_act(
        string scope, string text, bool held, Verdict next)
    {
        await using var rig = await Rig.WithSettings((Machine, Asking), (Grants, Granted));
        await using var agent = rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 role=builder")).Body)!["consumer"]!.GetValue<long>());
        Assert.Equal(Verdict.Admitted, (await agent.SendAsync(new Message("act.k@1", "work"))).Verdict);   // granted
        var (explained, name) = (JsonNode.Parse((await rig.Served(Explain, "role=builder")).Body)!, $"{Scope.Folder}/{scope}.json");
        if (held) rig.Platform.FailNextRead(Grants);   // an editor holds a sibling file as the write's reload reads

        var reply = await rig.Served(Write, $"scope={scope} replaces={explained["files"]![name]!.GetValue<string>()}", text);

        Assert.Equal(Written, reply.Kind);
        if (held) Assert.Equal(Rejected, (await rig.Told()).Kind);
        var changed = JsonNode.Parse((await rig.Told()).Body)!;   // where a file was held, the watch's report of the write reads again
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""{ "is": "write", "by": {{rig.Runtime.Consumer}} }"""), changed["cause"]), changed.ToJsonString());
        var answered = JsonNode.Parse(reply.Body)!;
        Assert.Equal(((held ? explained : changed)["revision"]!.GetValue<string>(), (bool?)!held), (answered["revision"]!.GetValue<string>(), answered["inForce"]?.GetValue<bool>()));
        Assert.Equal((text, text), (changed["changed"]![name]!.GetValue<string>(), await rig.OnDisk(name)));
        Assert.Equal(next, (await agent.SendAsync(new Message("act.k@1", "work"))).Verdict);   // a granted cell the write drops is asked again
    }

    [Fact]
    public async Task A_write_whose_hash_is_the_files_in_force_but_not_its_bytes_on_disk_is_refused_naming_theirs_and_nothing_is_written()
    {
        const string Broken = """{ "version": 2 }""";
        await using var rig = await Rig.WithSettings((Machine, Before));
        await rig.Edit(Machine, Broken);   // broken, so the file in force, whose hash the write names, stays as it was
        Assert.Equal(Rejected, (await rig.Told()).Kind);

        var reply = await rig.Served(Write, $"scope=machine replaces={Rig.Sha(Before)}", After);

        Assert.Equal(Refused, reply.Kind);
        Assert.Contains(Rig.Sha(Broken), reply.Text);
        Assert.Equal(Broken, await rig.OnDisk(Machine));
    }

    [Fact]
    public async Task An_explain_is_answered_with_what_a_prepare_at_its_role_and_place_gives_each_keys_origin_and_the_files_in_force()
    {
        (string Name, string Text)[] files =
        [
            (Machine, """{ "version": 1, "doors": { "d": { "kind": "act.d@1", "is": "tool" } }, "defaults": { "env": { "A": "1" } } }"""),
            ($"{Scope.Folder}/repositories/r.json", """{ "version": 1, "roles": { "builder": { "env": { "A": "2" }, "doors": { "split": "ask" } }, "reviewer": { "harness": "restricted" } } }"""),
        ];
        await using var rig = await Rig.WithSettings(files);

        var reply = await rig.Served(Explain, "role=builder workspace=w repository=r");

        var prepared = JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w repository=r")).Body)!.AsObject();
        var loaded = JsonNode.Parse(Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Loaded).Message.Body)!;
        var profile = Profile.Resolve([.. files.Select(f => SettingsFile.Read(Host.Wiring.Core, f.Text, Scope.Of(f.Name)!.Value.Scope))], new Place("w", Repository: "r"), "builder");
        prepared.Remove("consumer");
        prepared["asking"] = new JsonArray("reassign", "redirect", "split", "stop");
        prepared["effective"] = new JsonObject { ["ask"] = "allow", ["d"] = "allow", ["hand_back"] = "allow", ["helper.start"] = "allow", ["read_source"] = "allow", ["reassign"] = "ask", ["redirect"] = "ask", ["split"] = "ask", ["status"] = "allow", ["stop"] = "ask" };
        (prepared["origins"], prepared["files"]) = (JsonSerializer.SerializeToNode(profile.Origins, JsonSerializerOptions.Web), loaded["files"]!.DeepClone());
        Assert.Equal(Explained, reply.Kind);
        Assert.True(JsonNode.DeepEquals(prepared, JsonNode.Parse(reply.Body)), reply.Body);
        Assert.Equal(new SettingValue(files[1].Name, "roles.builder.doors.split", "ask"), Given.FromBody(reply.Body).Settings()["doors.redirect"]);
    }
}
