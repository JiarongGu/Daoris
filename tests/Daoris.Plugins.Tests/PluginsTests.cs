using System.Diagnostics;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Kernel.Tests;
using Xunit;

namespace Daoris.Plugins.Tests;

[Trait("Category", "Process")]
public class PluginsTests
{
    [Theory]
    [InlineData("cut", "plugin.json")]
    [InlineData("wire", "wire 9")]
    [InlineData("section", "panels")]
    [InlineData("speechless", "command")]
    [InlineData("outside", "outside its app folder")]
    [InlineData("reserved", "reserved")]
    public async Task A_manifest_that_does_not_read_is_refused_and_nothing_runs(string fault, string reason)
    {
        await using var rig = new Rig();
        var manifest = fault switch
        {
            "cut" => Rig.Manifest("ok")[..40],
            "wire" => Rig.Manifest("ok").Replace("\"wire\": 1", "\"wire\": 9"),
            "section" => Rig.Manifest("ok", extra: """, "panels": [ { "name": "board" } ]"""),
            "outside" => """{ "id": "stub", "version": "1.0.0", "wire": 1, "command": [ "${data}/run.exe" ], "routes": [ { "name": "land" } ] }""",
            "reserved" => Rig.Manifest("ok").Replace("\"id\": \"stub\"", "\"id\": \"held\""),   // the unit's own folder beside the plugins'
            _ => """{ "id": "stub", "version": "1.0.0", "wire": 1, "routes": [ { "name": "land" } ] }""",
        };
        var refused = Assert.Throws<PluginRefusedException>(() => rig.Plugins.Add(rig.Source(manifest), rig.Root));

        Assert.Contains(reason, refused.Message);
        Assert.Empty(rig.Plugins.List());
        Assert.False(Directory.Exists(rig.Sub("plugins/stub")));
        Assert.Throws<PluginRefusedException>(() => rig.Perform());
    }

    [Fact]
    public async Task A_plugin_is_off_until_it_is_switched_on_with_the_digest_of_what_it_declares()
    {
        await using var rig = new Rig();
        var source = rig.Source(Rig.Manifest("ok"));
        Assert.False(rig.Plugins.Add(source, rig.Root).On);
        Assert.Throws<PluginRefusedException>(() => rig.Perform());
        Assert.Throws<PluginRefusedException>(() => rig.Plugins.Switch("stub", true, rig.Root, "a digest it was never shown"));
        Assert.False(rig.Plugins.Get("stub")!.On);

        var row = await rig.Row("stub");   // what it declares, which its row's switch grants as the row was read
        Assert.Contains("routes/land", row.Detail!.Words!.Args!["declares"]);
        var stale = (await rig.Plugins.Rows.PressAsync(new Press(row.Id, "on", null, row.Version - 1, rig.Root), Rig.Bound)).Refusal!;
        Assert.Equal(("plugins.refused.changed", "stub"), (stale.Key, stale.Args!["plugin"]));   // a refusal is the catalogue's words, never English made here
        Assert.Null((await rig.Plugins.Rows.PressAsync(new Press(row.Id, "on", null, row.Version, rig.Root), Rig.Bound)).Refusal);
        Assert.Equal(Outcome.Pass, (await rig.Land()).Outcome);
    }

    [Fact]
    public async Task Adding_updating_and_accepting_need_plugin_accept_and_switching_needs_plugin_switch_each_refusal_naming_its_act_and_a_rule_gives_it()
    {
        await using var rig = new Rig();
        var helper = rig.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));
        var source = rig.Source(Rig.Manifest("ok"));
        void Needs(string act, Action call) { var refused = Assert.Throws<PluginRefusedException>(call).Reason; Assert.Equal(("plugins.refused.permission", act), (refused.Key, refused.Args!["act"])); }
        Needs(Acts.PluginAccept, () => rig.Plugins.Add(source, helper));
        Assert.Empty(rig.Plugins.List());
        rig.Permits.Give(helper, Acts.PluginAccept);
        var added = rig.Plugins.Add(source, helper);
        Needs(Acts.PluginAccept, () => rig.Plugins.Update("stub", Actor.Anonymous));
        Needs(Acts.PluginAccept, () => rig.Plugins.Accept("stub", "d", rig.Actors.Mint(ActorKind.Agent, null, new ActorScope("other"))));
        Needs(Acts.PluginSwitch, () => rig.Plugins.Switch("stub", true, helper, added.Granted));
        rig.Permits.Give(helper, Acts.PluginSwitch);
        rig.Plugins.Switch("stub", true, helper, added.Granted);
        Assert.True(rig.Plugins.Get("stub")!.On);
    }

    [Fact]
    public async Task A_plugin_whose_installed_manifest_no_longer_reads_says_why_on_its_row_in_the_catalogues_words()
    {
        await using var rig = new Rig();
        rig.Plugins.Add(rig.Source(Rig.Manifest("ok")), rig.Root);
        File.WriteAllText(Path.Combine(rig.Sub("plugins/stub"), "app", "plugin.json"), "{ cut");
        await rig.Restart();   // its row read afresh

        var detail = (await rig.Row("stub")).Detail!.Words!;
        Assert.Equal(("plugins.version.unread", "1.0.0", true), (detail.Key, detail.Args!["version"], detail.Parts!["why"].Key.StartsWith("plugins.refused.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_relative_command_starts_the_program_in_its_app_folder_never_one_it_wrote_into_its_data()
    {
        static string Answers(string words) => "require('readline').createInterface({ input: process.stdin }).on('line', l => { const p = JSON.parse(l).params; "
            + $"if (p.request) console.log(JSON.stringify({{ jsonrpc: '2.0', method: 'answer', params: {{ request: p.request, outcome: 'Pass', words: '{words}' }} }})); }});";
        await using var rig = new Rig();
        var source = rig.Source("""{ "id": "stub", "version": "1.0.0", "wire": 1, "command": [ "./main.cjs" ], "routes": [ { "name": "land" } ] }""");
        File.WriteAllText(Path.Combine(source, "main.cjs"), Answers("from its app folder"));
        rig.Plugins.Add(source, rig.Root);
        File.WriteAllText(Path.Combine(rig.Plugins.DataOf("stub"), "main.cjs"), Answers("from its data folder"));
        rig.Plugins.Switch("stub", true, rig.Root, rig.Plugins.Installed("stub").Digest);

        Assert.Equal("from its app folder", (await rig.Land()).Words);
    }

    [Fact]
    public async Task A_changed_surface_is_not_granted_until_root_accepts_it()
    {
        await using var rig = new Rig();
        var source = rig.On(Rig.Manifest("ok"));
        File.WriteAllText(Path.Combine(source, "plugin.json"), Rig.Manifest("ok", "2.0.0", """[ { "name": "land" }, { "name": "release" } ]"""));

        var offer = rig.Plugins.Update("stub", rig.Root);
        Assert.False(offer.Applied);
        Assert.Contains("+ routes/release", offer.Changes);
        Assert.Equal("1.0.0", rig.Plugins.Get("stub")!.Version);
        Assert.Throws<PluginRefusedException>(() => rig.Perform("stub/release"));

        rig.Plugins.Accept("stub", offer.Digest, rig.Root);
        Assert.Equal("2.0.0", rig.Plugins.Get("stub")!.Version);
        Assert.Equal(Outcome.Pass, (await rig.Land("stub/release")).Outcome);
    }

    [Fact]
    public async Task The_stub_answers_a_route_request_as_an_actor_of_its_own_and_hears_a_public_kind()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("ok"));

        var end = await rig.Land();
        Assert.Equal((Outcome.Pass, "opened stub request 1 for work at https://example.test/r.git under run-1/c0ffee"), (end.Outcome, end.Words));   // the remote and the key the frame carried
        var plugin = rig.Actors.Get(end.By)!;
        Assert.Equal(ActorKind.Plugin, plugin.Kind);
        Assert.True(Separation.Allows(plugin, rig.Root.Session));

        var heard = rig.Heard("stub/heard", "s1");
        rig.Public("s1");
        Assert.Equal(ActorKind.Plugin, rig.Actors.Get((await heard).Actor)!.Kind);
    }

    [Fact]
    public async Task A_plugins_rows_are_served_as_written_under_their_own_ids_in_its_order_with_whose_they_are_and_a_press_at_the_version_shown_returns_to_it_as_roots()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("ok", extra: """, "rows": [ { "name": "status" } ]"""));

        var row = await rig.Served(r => r.Id == "plugin-row/stub/status/status");
        Assert.Equal(("Stub status: ready", "plugins.row.whose", "actor.plugin", Shape.Inline), (row.Title.Authored, row.Detail!.Words!.Key, row.Detail.Words.Parts!["plugin"].Key, row.Shape));
        Assert.Equal((rig.Clock.Now, "refresh", "Refresh now"), (row.Evidence.AsOf, row.Acts.Single().Verb, row.Acts.Single().Label.Args!["label"]));   // its words as written
        Assert.Equal(Shape.Well, (await rig.Served(r => r.Id == "plugin-row/stub/status/log")).Shape);
        Assert.Equal(["plugin-row/stub/status/status", "plugin-row/stub/status/log"], (await rig.Served(r => r.Id == "plugin-entry/stub/status")).Children);   // the order it gave

        Assert.NotNull((await rig.Plugins.Served.PressAsync(new Press(row.Id, "delete", null, row.Version, rig.Root), Rig.Bound)).Refusal);   // a verb the row never offered
        Assert.NotNull((await rig.Plugins.Served.PressAsync(new Press(row.Id, "refresh", null, row.Version - 1, rig.Root), Rig.Bound)).Refusal);   // a row read before it moved
        Assert.Null((await rig.Plugins.Served.PressAsync(new Press(row.Id, "refresh", null, row.Version, rig.Root), Rig.Bound)).Refusal);
        await rig.Served(r => r.Title.Authored == $"Stub status: refresh on status by {rig.Root.Id}");   // it heard the press on its own row as root's, and its rows were asked again
        Assert.Contains(rig.Bus.Journal(), p => p.Kind == "request.opened@1" && p.Subject == "plugin/stub" && p.Actor == rig.Root.Id);
    }

    [Theory]
    [InlineData("many", "more than 50")]
    [InlineData("""[ { "id": "a", "title": "t", "acts": [ { "verb": "a", "label": "a" }, { "verb": "b", "label": "b" }, { "verb": "c", "label": "c" }, { "verb": "d", "label": "d" } ] } ]""", "more than 3")]
    [InlineData("long", "title")]
    [InlineData("""[ { "id": "a", "title": "t", "state": "NeedsYou" } ]""", "may not set")]
    [InlineData("""[ { "id": "a", "title": "t", "shape": "Fact" } ]""", "may not set")]
    [InlineData("""[ { "title": "t" } ]""", "id")]
    [InlineData("""[ { "id": "a", "title": "t", "form": { "verb": "keep", "label": "Keep", "prompt": "Paste it" } } ]""", "form without")]
    [InlineData("""[ { "id": "a", "title": "t", "form": { "verb": "keep", "label": "Keep", "field": "token", "prompt": "Paste it", "confidential": "true" } } ]""", "confidential")]   // never drawn in clear
    public async Task An_answer_past_the_bounds_or_with_a_row_a_plugin_may_not_set_is_refused_whole_and_logged(string rows, string why)
    {
        await using var rig = new Rig();
        rows = rows switch
        {
            "many" => new System.Text.Json.Nodes.JsonArray([.. Enumerable.Range(0, 51).Select(i => new System.Text.Json.Nodes.JsonObject { ["id"] = $"r{i}", ["title"] = "t" })]).ToJsonString(),
            "long" => $$"""[ { "id": "a", "title": "{{new string('x', 201)}}" } ]""",
            _ => rows,
        };
        File.WriteAllText(Path.Combine(rig.Plugins.DataOf("stub"), "rows.json"), rows);
        rig.On(Rig.Manifest("ok", extra: """, "rows": [ { "name": "status" } ]"""));

        await rig.Land();   // answered after its rows, which were heard first

        Assert.Contains(rig.Logged, l => l.Contains("refused its rows for status") && l.Contains(why));
        Assert.Empty(rig.Snapshot(rig.Plugins.Served));
    }

    [Fact]
    public async Task An_entry_an_accepted_update_removes_takes_its_rows_from_the_studio_and_a_rows_request_that_ended_unanswered_is_let_go()
    {
        await using var rig = new Rig();
        var source = rig.On(Rig.Manifest("ok", extra: """, "rows": [ { "name": "status" } ]"""));
        await using var watched = rig.Plugins.Served.Watch(Rig.Bound).GetAsyncEnumerator();
        while (await watched.MoveNextAsync() && watched.Current is not Upserted { Row.Id: "plugin-row/stub/status/status" }) { }

        File.WriteAllText(Path.Combine(source, "plugin.json"), Rig.Manifest("silent", "2.0.0", extra: """, "rows": [ { "name": "other" } ]"""));
        rig.Plugins.Accept("stub", rig.Plugins.Update("stub", rig.Root).Digest, rig.Root);

        while (await watched.MoveNextAsync() && watched.Current is not Removed { Id: "plugin-row/stub/status/status" }) { }   // the entry it no longer declares shows nothing
        var unanswered = rig.Bus.Unended().Single(r => r.Asked.Subject == "plugin/stub").Id;
        rig.Clock.Now += TimeSpan.FromMinutes(2);   // the silent plugin's rows request times out
        await rig.Bus.WaitAsync(new Wait(Request: unanswered), Rig.Bound);
        rig.Plugins.Switch("stub", false, rig.Root);
        rig.Plugins.Switch("stub", true, rig.Root, rig.Plugins.Installed("stub").Digest);
    }

    [Fact]
    public async Task A_plugins_crash_ends_its_open_requests_broken()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("crash"));

        var end = await rig.Land();
        Assert.Equal(Outcome.Broken, end.Outcome);
        Assert.Contains("code 3", end.Words);
        Assert.Equal(ActorKind.Job, rig.Actors.Get(end.By)!.Kind);
    }

    [Fact]
    public async Task A_plugin_cannot_emit_a_core_kind_or_act_as_another_actor()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("impostor"));
        var other = rig.Bus.Open(new Request("role:supervisor", rig.Clock.Now.AddMinutes(5), "s1"), rig.Root);
        File.WriteAllText(Path.Combine(rig.Plugins.DataOf("stub"), "forge.txt"), other);
        File.WriteAllText(Path.Combine(rig.Plugins.DataOf("stub"), "root.txt"), rig.Root.Id);

        var end = await rig.Land();   // it answers its own request after the emit and the forged answer

        Assert.Equal(Outcome.Pass, end.Outcome);
        Assert.Null(rig.Bus.Request(other)!.End);
        var emitted = Assert.Single(rig.Bus.Journal(), p => p.Kind.EndsWith("delivery.wake@1", StringComparison.Ordinal));
        Assert.Equal(("stub/delivery.wake@1", end.By), (emitted.Kind, emitted.Actor));
    }

    [Fact]
    public async Task Its_data_folder_survives_an_update()
    {
        await using var rig = new Rig();
        var source = rig.Source(Rig.Manifest("ok"));
        File.WriteAllText(Path.Combine(source, "old.txt"), "gone after the update");
        rig.Plugins.Add(source, rig.Root);
        var token = Path.Combine(rig.Plugins.DataOf("stub"), "token.json");
        File.WriteAllText(token, "the plugin's own sign-in");
        File.Delete(Path.Combine(source, "old.txt"));
        File.WriteAllText(Path.Combine(source, "plugin.json"), Rig.Manifest("ok", "1.1.0"));

        Assert.True(rig.Plugins.Update("stub", rig.Root).Applied);   // the same surface needs no new grant

        Assert.Equal("1.1.0", rig.Plugins.Get("stub")!.Version);
        Assert.Equal("the plugin's own sign-in", File.ReadAllText(token));
        Assert.False(File.Exists(rig.Sub("plugins/stub/app/old.txt")));
    }

    [Fact]
    public async Task An_install_follows_no_link_and_keeps_the_installed_app_until_the_new_copy_is_whole()
    {
        await using var rig = new Rig();
        var outside = Directory.CreateDirectory(rig.Sub("outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "not the plugin's");
        var source = rig.On(Rig.Manifest("ok"));
        using (var link = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", Path.Combine(source, "linked"), outside]) { CreateNoWindow = true, RedirectStandardOutput = true })!)
            Assert.True(link.WaitForExit(30_000) && link.ExitCode == 0);

        Assert.True(rig.Plugins.Update("stub", rig.Root).Applied);
        Assert.False(Directory.Exists(rig.Sub("plugins/stub/app/linked")));   // a junction could lead anywhere, or loop

        File.WriteAllText(Path.Combine(source, "a.txt"), "held open");
        using (new FileStream(Path.Combine(source, "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Throws<PluginRefusedException>(() => rig.Plugins.Update("stub", rig.Root));
        Assert.Equal(Outcome.Pass, (await rig.Land()).Outcome);   // the copy that failed left the one installed
    }

    [Fact]
    public async Task A_start_while_its_row_is_read_neither_hangs_nor_shows_the_plugin_idle()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("ok"));
        await using var rows = rig.Plugins.Rows.Watch(Rig.Bound).GetAsyncEnumerator();
        Assert.True(await rows.MoveNextAsync());   // on, not started

        rig.Reads.Hold(2);
        var reading = Task.Run(() => rig.Row("stub"));   // a refresh, held as it begins, before it asks whether the plugin runs
        await rig.Reads.Arrived(Rig.Bound);
        var landing = Task.Run(() => rig.Land());   // the plugin's start, held at the clock read that stamps when it began
        await rig.Reads.Arrived(Rig.Bound);
        rig.Reads.Release();

        Assert.Equal(Outcome.Pass, (await landing.WaitAsync(Rig.Bound)).Outcome);
        await reading.WaitAsync(Rig.Bound);
        do Assert.True(await rows.MoveNextAsync()); while (rows.Current is Settled);
        var working = ((Upserted)rows.Current).Row;
        Assert.Equal((RowState.Working, (DateTimeOffset?)rig.Clock.Now), (working.State, working.Since));   // its first change since the start, saying since when it runs
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_plugin_inherits_nothing_of_the_hosts_environment_but_what_starts_a_program_its_own_names_and_the_profile_of_a_cli_it_was_granted(bool cli)
    {
        Environment.SetEnvironmentVariable("DAORIS_PLUGINS_TEST_SECRET", "a key of the host's");
        await using var rig = new Rig();
        rig.On(Rig.Manifest("env", extra: cli ? """, "cli": [ "gh" ]""" : ""));

        var said = (await rig.Land()).Words.Split('\n');

        var data = rig.Plugins.DataOf("stub");
        Assert.DoesNotContain(said, v => v.StartsWith("DAORIS_PLUGINS_TEST_SECRET=", StringComparison.OrdinalIgnoreCase));
        foreach (var profile in new[] { "USERPROFILE", "APPDATA", "LOCALAPPDATA" })   // where root's `gh auth login` or `az login` is found
            Assert.Equal(cli, said.Contains($"{profile}={Environment.GetEnvironmentVariable(profile)}"));
        Assert.Contains("DAORIS_PLUGIN_ID=stub", said);
        Assert.Contains($"DAORIS_PLUGIN_DATA={data}", said);
        Assert.Contains("DAORIS_PLUGIN_WIRE=1", said);
        Assert.Contains(said, v => v.StartsWith($"TEMP={data}{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_cli_whose_profile_a_plugin_is_granted_joins_its_digest_and_its_row_names_it_for_roots_switch()
    {
        await using var rig = new Rig();
        var plain = Manifest.Read(rig.Source(Rig.Manifest("ok"))).Digest;
        rig.Plugins.Add(rig.Source(Rig.Manifest("ok", extra: """, "cli": [ "gh" ]""")), rig.Root);

        var grants = (await rig.Row("stub")).Detail!.Words!.Parts!["grants"];

        Assert.NotEqual(plain, rig.Plugins.Installed("stub").Digest);
        Assert.Equal(("plugins.grants.cli", "gh"), (grants.Key, grants.Args!["cli"]));
    }

    [Fact]
    public async Task What_root_gives_a_plugins_own_form_reaches_that_plugin_alone_and_daoris_writes_it_into_no_file_row_log_or_journal()
    {
        await using var rig = new Rig();
        var given = "given-" + Guid.NewGuid().ToString("N");
        var data = rig.Plugins.DataOf("stub");
        File.WriteAllText(Path.Combine(data, "rows.json"), """[ { "id": "token", "title": "Its token", "form": { "verb": "keep", "label": "Keep", "field": "token", "prompt": "Paste it", "confidential": true } } ]""");
        rig.On(Rig.Manifest("ok", extra: """, "rows": [ { "name": "settings" } ]"""));

        var row = await rig.Served(r => r.Id == "plugin-row/stub/settings/token");
        Assert.Equal((Shape.Form, "keep", "token", true, "Paste it", true), (row.Shape, row.Form!.Send.Verb, row.Form.Field, row.Form.Confidential, row.Form.FieldLabel.Args!["label"], row.Form.Titled));   // its title drawn over the field
        Assert.Null((await rig.Plugins.Served.PressAsync(new Press(row.Id, "keep", JsonSerializer.SerializeToElement(new { token = given }), row.Version, rig.Root), Rig.Bound)).Refusal);
        await rig.Served(r => r.Id == row.Id && r.State == RowState.Done);   // the plugin kept what was given, and its row, asked again, says so

        Assert.Equal($$"""{"token":"{{given}}"}""", File.ReadAllText(Path.Combine(data, "kept.json")));   // the press's payload, as root gave it
        Assert.Equal(Path.Combine(data, "kept.json"), Assert.Single(Leaks.In(rig.Sub(""), given)));   // the plugin's own keeping alone: no actor, bus, journal or held record
        Assert.DoesNotContain(given, JsonSerializer.Serialize(rig.Snapshot(rig.Plugins.Served)) + JsonSerializer.Serialize(rig.Snapshot(rig.Plugins.Rows)));
        lock (rig.Logged) Assert.DoesNotContain(rig.Logged, l => l.Contains(given));
    }

    [Fact]
    public async Task A_served_answer_the_same_as_the_last_sends_nothing_however_later_it_was_asked()
    {
        await using var rig = new Rig();
        var served = (ServedRows)rig.Plugins.Served;
        static System.Text.Json.Nodes.JsonArray Said(string title) => [new System.Text.Json.Nodes.JsonObject { ["id"] = "status", ["title"] = title }];
        await using var watched = served.Watch(Rig.Bound).GetAsyncEnumerator();
        var watching = watched.MoveNextAsync();   // watching before the first answer, so its snapshot is empty and each send is heard
        async Task<Row> Next() => await watched.MoveNextAsync() ? ((Upserted)watched.Current).Row : throw new InvalidOperationException("the watch ended");

        Assert.Null(served.Take("stub", "status", Said("ready"), rig.Root, rig.Clock.Now));
        Assert.Null(served.Take("stub", "status", Said("ready"), rig.Root, rig.Clock.Now.AddMinutes(1)));   // the same answer, asked again later
        Assert.Null(served.Take("stub", "status", Said("done"), rig.Root, rig.Clock.Now.AddMinutes(2)));

        Assert.True(await watching);
        while (watched.Current is Settled) Assert.True(await watched.MoveNextAsync());   // past the empty snapshot's end
        var first = ((Upserted)watched.Current).Row;
        Assert.Equal("plugin-entry/stub/status", (await Next()).Id);
        var changed = await Next();   // the next change is the third answer's: the second sent nothing
        Assert.Equal(("ready", "done", first.Version + 1), (first.Title.Authored, changed.Title.Authored, changed.Version));
    }

    [Fact]
    public async Task A_plugin_rows_reading_time_alone_does_not_move_its_version()
    {
        await using var rig = new Rig();
        rig.Plugins.Add(rig.Source(Rig.Manifest("ok")), rig.Root);
        var row = await rig.Row("stub");

        rig.Clock.Now = rig.Clock.Now.AddMinutes(5);
        var again = await rig.Row("stub");   // read again by the watch, five minutes on

        Assert.Equal((row.Version, row.Evidence.AsOf), (again.Version, again.Evidence.AsOf));
    }

    [Fact]
    public async Task A_switch_pressed_on_a_row_read_before_another_process_accepted_an_update_is_refused_as_it_would_grant_what_root_never_read()
    {
        await using var rig = new Rig();
        var source = rig.Source(Rig.Manifest("ok"));
        rig.Plugins.Add(source, rig.Root);
        var row = await rig.Row("stub");
        File.WriteAllText(Path.Combine(source, "plugin.json"), Rig.Manifest("ok", "2.0.0", """[ { "name": "land" }, { "name": "release" } ]"""));
        await using (var cli = new Plugins(new PluginOptions(rig.Sub("plugins"), rig.Bus, rig.Actors, rig.Reads, rig.Permits) { Processes = new HeldProcesses(rig.Sub("plugins/held")) }))   // the command line: another process over the same folder
            cli.Accept("stub", cli.Update("stub", rig.Root).Digest, rig.Root);

        var refused = (await rig.Plugins.Rows.PressAsync(new Press(row.Id, "on", null, row.Version, rig.Root), Rig.Bound)).Refusal;

        Assert.Equal("plugins.refused.changed", refused?.Key);
        Assert.False(rig.Plugins.Get("stub")!.On);
    }

    [Fact]
    public async Task A_routes_state_is_asked_apart_from_its_perform_under_the_same_key_and_its_answer_ends_the_request()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("abandoned"));

        Assert.Equal(Outcome.Pass, (await rig.Land()).Outcome);   // it performs as any
        var state = await rig.Land(kind: RouteCall.State);

        Assert.Equal((Outcome.Refused, "stub request 1 was closed without merging under run-1/c0ffee"), (state.Outcome, state.Words));
    }

    [Theory]
    [InlineData("deaf", "read none of the last 8 frames")]
    [InlineData("endless", "line ran past")]
    [InlineData("flood", "emitted more than 200 facts in a second")]
    public async Task A_plugin_that_stops_reading_writes_a_line_without_end_or_floods_is_ended_broken_and_the_host_serves_on(string mode, string why)
    {
        await using var rig = new Rig(o => o with { Queue = 8 });
        rig.On(Rig.Manifest(mode));

        var request = rig.Perform();
        for (var i = 0; mode == "deaf" && rig.Plugins.RunningSince("stub") is not null && i < 5000; i++) rig.Perform();   // until its pipe and its queue are full
        await rig.Bus.WaitAsync(new Wait(Request: request), Rig.Bound);

        var end = rig.Bus.Request(request)!.End!;
        Assert.Equal(Outcome.Broken, end.Outcome);
        Assert.Contains(why, end.Words);
        Assert.Empty(rig.Held.LivePrograms());
        Assert.Empty(rig.Bus.Stalled);
        Assert.Equal(RowState.Idle, (await rig.Row("stub")).State);
    }

    [Fact]
    public async Task A_frame_the_host_cannot_act_on_is_logged_and_passed_over_and_the_plugin_answers_on()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("garbled"));

        Assert.Equal(Outcome.Pass, (await rig.Land()).Outcome);
        Assert.Contains(rig.Logged, l => l.Contains("passed over"));
    }

    [Fact]
    public async Task A_request_the_bus_timed_out_is_no_longer_open_so_the_plugin_is_ended_after_its_idle_span()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("silent"));
        var request = rig.Perform();   // due in a minute
        await using var rows = rig.Plugins.Rows.Watch(Rig.Bound).GetAsyncEnumerator();
        Assert.True(await rows.MoveNextAsync());
        Assert.Equal(RowState.Working, ((Upserted)rows.Current).Row.State);

        rig.Clock.Now += TimeSpan.FromMinutes(2);
        await rig.Bus.WaitAsync(new Wait(Request: request), Rig.Bound);
        await rig.Clock.UntilWaiting(rig.Clock.Now + TimeSpan.FromMinutes(5), Rig.Bound);   // resting, nothing open
        rig.Clock.Now += TimeSpan.FromMinutes(5);

        do Assert.True(await rows.MoveNextAsync()); while (rows.Current is Settled);
        Assert.Equal(RowState.Idle, ((Upserted)rows.Current).Row.State);
        Assert.Equal(Outcome.TimedOut, rig.Bus.Request(request)!.End!.Outcome);
        Assert.Empty(rig.Held.LivePrograms());
    }

    [Fact]
    public async Task The_idle_end_set_for_a_process_that_ended_never_stops_the_one_started_after_it()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("once"));
        await using var rows = rig.Plugins.Rows.Watch(Rig.Bound).GetAsyncEnumerator();
        Assert.True(await rows.MoveNextAsync());
        var first = await rig.Land();   // it rests, its idle end set five minutes on, and exits
        do Assert.True(await rows.MoveNextAsync());
        while (rows.Current is not Upserted { Row.State: RowState.Idle });

        rig.Clock.Now += TimeSpan.FromMinutes(4);
        var second = await rig.Land();
        rig.Clock.Now += TimeSpan.FromMinutes(2);   // past the first's idle end, before the second's
        var third = await rig.Land();

        Assert.NotEqual(first.By, second.By);
        Assert.Equal(second.By, third.By);   // the second process answered again
    }

    [Fact]
    public async Task A_start_ends_broken_what_a_host_before_it_left_open_to_a_plugin_and_the_ask_again_is_answered()
    {
        await using var rig = new Rig();
        rig.On(Rig.Manifest("ok"));
        var left = rig.Bus.Open(new Request(Plugins.Answerer + "stub", rig.Clock.Now.AddMinutes(1), "run-1"), rig.Root);   // a host died before its plugin answered

        await rig.Restart();

        Assert.Equal(Outcome.Broken, rig.Bus.Request(left)!.End!.Outcome);
        Assert.Equal(Outcome.Pass, (await rig.Land()).Outcome);
    }
}

/// <summary>A home's plugins over a scratch folder under the worktree's ignored `_fixtures/`, with the bus (its waiter running) and the actors they need, on
/// a clock the test sets.</summary>
sealed class Rig : IAsyncDisposable
{
    public static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;

    /// <summary>The runtime's own `dotnet`, by its full path: a command the manifest declares absolute.</summary>
    static readonly string Dotnet = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..",
        OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    readonly string root;
    readonly FactLog<string> publicFacts;
    readonly CancellationTokenSource running = new();
    readonly Func<PluginOptions, PluginOptions> shape;
    public readonly FakeClock Clock = new();
    /// <summary>The plugins unit's clock: the test's, whose reads a test can hold.</summary>
    public readonly HoldingClock Reads;
    public readonly Actors Actors;
    public readonly Bus Bus;
    public readonly FakePermits Permits = new();
    public readonly List<string> Logged = [];
    public Plugins Plugins;

    public Rig(Func<PluginOptions, PluginOptions>? shape = null)
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
 root = Path.Combine(at, "_fixtures", "plugins-tests", Guid.NewGuid().ToString("N")[..10]);
        Reads = new HoldingClock(Clock);
        Actors = new Actors(Sub("actors"), Clock);
        Bus = new Bus(Sub("bus"), Clock, Actors.Mint(ActorKind.Job, null, new ActorScope("bus")));
        _ = Bus.RunAsync(running.Token).ContinueWith(_ => { }, TaskScheduler.Default);
        this.shape = shape ?? (o => o);
        Plugins = Open();
        publicFacts = new FactLog<string>(Sub("unit"), "facts", Clock);
        Bus.Attach("unit", publicFacts);
    }

    Plugins Open() => new(shape(new PluginOptions(Sub("plugins"), Bus, Actors, Reads, Permits) { Log = words => { lock (Logged) Logged.Add(words); }, Processes = new HeldProcesses(Sub("plugins/held")) }));

    /// <summary>The unit opened again over the same folders, as a start of the host opens it.</summary>
    public async Task Restart()
    {
        await Plugins.DisposeAsync();
        Plugins = Open();
    }

    public Actor Root => Actors.Root;

    public IProcesses Held => Plugins.Held;

    public string Sub(string name) => Path.Combine(root, name);

    /// <summary>The stub's manifest: its command runs this assembly as the stub plugin in <paramref name="mode"/>.</summary>
    public static string Manifest(string mode, string version = "1.0.0", string routes = """[ { "name": "land" } ]""", string extra = "")
    {
        var command = JsonSerializer.Serialize(new[] { Dotnet, Path.Combine(AppContext.BaseDirectory, "Daoris.Plugins.Tests.dll"), "stub", mode });
        return $$"""{ "id": "stub", "version": "{{version}}", "wire": 1, "command": {{command}}, "routes": {{routes}}, "subscribes": [ "test.public" ]{{extra}} }""";
    }

    /// <summary>A plugin's folder as its author keeps it, holding <paramref name="manifest"/>.</summary>
    public string Source(string manifest)
    {
        var folder = Directory.CreateDirectory(Sub("source-" + Guid.NewGuid().ToString("N")[..6])).FullName;
        File.WriteAllText(Path.Combine(folder, "plugin.json"), manifest);
        return folder;
    }

    /// <summary>Added and switched on by root; returns its source folder.</summary>
    public string On(string manifest)
    {
        var source = Source(manifest);
        Plugins.Add(source, Root);
        Plugins.Switch("stub", true, Root, Plugins.Installed("stub").Digest);   // the digest `plugin add` showed
        return source;
    }

    public string Perform(string route = "stub/land", string kind = RouteCall.Perform) =>
        Plugins.Ask(kind, new RouteCall(route, "r", "work", "main", "c0ffee", "run-1/c0ffee", "https://example.test/r.git"), "run-1", Root, Clock.Now.AddMinutes(1));

    /// <summary>The route asked (performed, unless another kind is named), and how its request ended.</summary>
    public async Task<Reply> Land(string route = "stub/land", string kind = RouteCall.Perform)
    {
        var request = Perform(route, kind);
        await Bus.WaitAsync(new Wait(Request: request), Bound);
        return Bus.Request(request)!.End!;
    }

    /// <summary>A public fact about the subject, journaled from a unit's log.</summary>
    public void Public(string subject) => publicFacts.Append("public", new Envelope("test.public@1", subject, Root.Id));

    /// <summary>The first pointer of the kind (by name) about the subject, from a subscription made now.</summary>
    public async Task<Pointer> Heard(string kind, string subject)
    {
        var heard = new TaskCompletionSource<Pointer>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var _ = Bus.Subscribe(new Subscriber("heard-" + Guid.NewGuid().ToString("N")[..6], [kind], (p, _) =>
        {
            if (p.Subject == subject) heard.TrySetResult(p);
            return Task.CompletedTask;
        }));
        return await heard.Task.WaitAsync(Bound);
    }

    /// <summary>The plugin's row as a watch begun now reads it.</summary>
    public async Task<Row> Row(string id)
    {
        await foreach (var change in Plugins.Rows.Watch(Bound))
            if (change is Upserted { Row: var row } && row.Id == "plugin/" + id) return row;
        throw new InvalidOperationException($"no row for {id}");
    }

    /// <summary>The rows a source holds now: its watch's snapshot, read to its end (`Settled`).</summary>
    public List<Row> Snapshot(IRowSource source)
    {
        using var stop = new CancellationTokenSource();
        var rows = new List<Row>();
        var watched = source.Watch(stop.Token).GetAsyncEnumerator();
        for (var next = watched.MoveNextAsync(); next.IsCompleted && next.Result && watched.Current is Upserted u; next = watched.MoveNextAsync()) rows.Add(u.Row);
        stop.Cancel();
        return rows;
    }

    /// <summary>The first row the plugins serve that matches, as a watch begun now reads it.</summary>
    public async Task<Row> Served(Func<Row, bool> match)
    {
        await foreach (var change in Plugins.Served.Watch(Bound))
            if (change is Upserted { Row: var row } && match(row)) return row;
        throw new InvalidOperationException("no such row");
    }

    public async ValueTask DisposeAsync()
    {
        await Plugins.DisposeAsync();
        running.Cancel();
        try { Directory.Delete(root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The test's clock whose reads can be held: after <see cref="Hold"/>, that many reads each say they arrived and wait for <see cref="Release"/>.</summary>
sealed class HoldingClock(FakeClock inner) : TimeProvider
{
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => inner.CreateTimer(callback, state, dueTime, period);

    public override DateTimeOffset GetUtcNow() => Now;

    readonly SemaphoreSlim arrived = new(0);
    readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    int held;

    public DateTimeOffset Now
    {
        get
        {
            if (Interlocked.Decrement(ref held) >= 0)
            {
                arrived.Release();
                released.Task.Wait();
            }
            return inner.Now;
        }
    }

    public void Hold(int reads) => Volatile.Write(ref held, reads);

    public Task Arrived(CancellationToken ct) => arrived.WaitAsync(ct);

    public void Release() => released.TrySetResult();
}
