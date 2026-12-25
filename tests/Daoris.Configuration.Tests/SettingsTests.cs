using System.Text;
using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Configuration.Tests;

public sealed class SettingsTests
{
    const string Declares = """ "doors": { "d": { "kind": "act.d@1", "is": "tool" } } """;
    const string BuiltIns = "ask=act.ask@1 Tool Allow; board=act.board@1 Tool Refused; hand_back=act.hand_back@1 Tool Allow; hand_over=act.hand_over@1 Tool Refused; "
        + "helper.start=act.helper.start@1 Tool Allow; learn=act.learn@1 Tool Refused; read_source=act.read_source@1 Tool Allow; reassign=act.reassign@1 Tool Ask; record=act.record@1 Tool Refused; "
        + "redirect=act.redirect@1 Tool Refused; split=act.split@1 Tool Refused; status=act.status@1 Tool Allow; stop=act.stop@1 Tool Refused; wait=act.wait@1 Tool Refused";

    static string Text(params string[] parts) => "{ \"version\": 1" + string.Concat(parts.Select(p => ", " + p)) + " }";

    [Theory]
    [InlineData("hand_back", "act.hand_back@2", "tool")]
    [InlineData("helper.start", "act.start@1", "mcp")]
    [InlineData("send", "act.oth*", "plugin")]
    public void An_offered_door_must_match_its_publication(string door, string kind, string type)
    {
        var text = Text($$""" "doors": { "{{door}}": { "kind": "{{kind}}", "is": "{{type}}" } } """);
        var why = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine));
        Assert.Contains(RuntimeProtocol.Act(door), why.Message);
    }

    static string Sets(string block, string cell) => block == "defaults"
        ? $$""" "defaults": { "doors": { "d": "{{cell}}" } } """
        : $$""" "roles": { "builder": { "doors": { "d": "{{cell}}" } }, "reader": { "doors": { "d": "allow" } } } """;

    static (Scope Scope, bool Grants, string Block)[] Layers(Scope narrow) =>
    [
        (Scope.Machine, false, "defaults"), (Scope.Machine, false, "roles.builder"), (Scope.Machine, true, "roles.builder"),
        (Scope.Workspace("w"), false, "defaults"), (Scope.Workspace("w"), false, "roles.builder"), (Scope.Workspace("w"), true, "roles.builder"),
        (narrow, false, "defaults"), (narrow, false, "roles.builder"), (narrow, true, "roles.builder"),
    ];

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    [InlineData(7, false)]
    [InlineData(8, false)]
    [InlineData(9, false)]
    [InlineData(9, true)]
    public void Each_layer_wins_over_those_before_it_and_is_the_keys_origin(int count, bool room)
    {
        var layers = Layers(room ? Scope.Room("r", "w") : Scope.Repository("r"))[..count];
        var files = layers.GroupBy(l => (l.Scope, l.Grants)).Select(g =>
        {
            var parts = g.Select(l => l.Grants ? $$""" "roles": { "builder": { {{Declares}} } } """ : Sets(l.Block, "ask")).ToList();
            if (g.Key == (Scope.Machine, false)) parts.Add(Declares);
            return SettingsFile.Read(Host.Wiring.Core, Text([.. parts]), g.Key.Scope, g.Key.Grants);
        });
        var elsewhere = SettingsFile.Read(Host.Wiring.Core, Text(""" "defaults": { "harness": "restricted" } """), Scope.Workspace("v"));

        var profile = Profile.Resolve([elsewhere, .. files.Reverse()], room ? new Place("w", Room: "r") : new Place("w", Repository: "r"), "builder");

        var last = layers[^1];
        Assert.Equal(new Origin(last.Scope.File(last.Grants), last.Block + ".doors.d"), profile.Origins["doors.d"]);
        Assert.Equal(last.Grants ? Cell.Allow : Cell.Ask, profile.Doors["d"].Cell);
        Assert.Equal(Harness.Full, profile.Harness);
    }

    [Theory]
    [InlineData(StringComparison.OrdinalIgnoreCase, "PATH=/narrow home=/mine", "env.PATH=settings/repositories/r.json env.home=settings/machine.json")]
    [InlineData(StringComparison.Ordinal, "HOME=/role PATH=/narrow Path=/wide home=/mine",
        "env.HOME=settings/machine.json env.PATH=settings/repositories/r.json env.Path=settings/machine.json env.home=settings/machine.json")]
    public void A_variable_is_replaced_and_shadowed_only_where_the_system_takes_two_names_for_one(StringComparison names, string env, string origins)
    {
        var machine = SettingsFile.Read(Host.Wiring.Core, Text(""" "accounts": { "q": [{ "name": "mine", "env": { "home": "/mine" } }] } """,
            """ "defaults": { "env": { "Path": "/wide", "HOME": "/role" }, "cast": { "provider": "q" } } """), Scope.Machine);
        var repository = SettingsFile.Read(Host.Wiring.Core, Text(""" "defaults": { "env": { "PATH": "/narrow" } } """), Scope.Repository("r"));

        var profile = Profile.Resolve([machine, repository], new Place("w", Repository: "r"), "builder", variables: StringComparer.FromComparison(names));

        Assert.Equal("mine", profile.Cast.Account);
        Assert.Equal(env, string.Join(" ", profile.Env.Select(e => $"{e.Key}={e.Value}")));
        Assert.Equal(origins, string.Join(" ", profile.Origins.Where(o => o.Key.StartsWith("env.", StringComparison.Ordinal)).Select(o => $"{o.Key}={o.Value.File}")));
    }

    [Fact]
    public void An_account_at_a_site_brings_where_it_lives_and_takes_no_search_path_of_this_system()
    {
        static SettingsFile Machine(string site) => SettingsFile.Read(Host.Wiring.Core, Text(
            $$""" "accounts": { "q": [{ "name": "mine", "site": "{{site}}", "env": { "HOME": "~/mine" } }] } """,
            """ "defaults": { "env": { "PATH": "/here", "TOOL": "x" }, "cast": { "provider": "q" } } """), Scope.Machine);

        var given = Given.Of(null, Profile.Resolve([Machine("hill:1")], new Place("w"), "builder"), "");

        Assert.Equal("hill:1", given.Site);
        Assert.Equal("HOME=~/mine TOOL=x", string.Join(" ", given.Env.Select(e => $"{e.Key}={e.Value}")));
        Assert.Equal(given.Site, Given.FromBody(given.ToBody()).Site);
        Assert.NotEqual(Account.Id("/mine", "Me"), Account.Id("/mine", "Me", given.Site));
        Assert.Throws<FormatException>(() => Machine(""));
    }

    [Theory]
    [InlineData(""" "doors": { "d": { "kind": "act.d*", "is": "mcp" } } """, "d=act.d* Mcp Allow; " + BuiltIns, "declared.doors.d=settings/repositories/r.json doors.d")]
    [InlineData(""" "defaults": { "doors": { "x": "ask" } } """, "d=act.d@1 Tool Allow; " + BuiltIns, "declared.doors.d=settings/machine.json doors.d")]
    [InlineData(""" "doors": { "e": { "kind": "act.e@1", "is": "mcp" } } """, "d=act.d@1 Tool Allow; e=act.e@1 Mcp Allow; " + BuiltIns,
        "declared.doors.d=settings/machine.json doors.d; declared.doors.e=settings/repositories/r.json doors.e")]
    public void The_doors_are_the_declared_ones_each_as_its_narrowest_declaration_says_with_that_declarations_origin(string repository, string doors, string origins)
    {
        var profile = Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, Text(Declares), Scope.Machine), SettingsFile.Read(Host.Wiring.Core, Text(repository), Scope.Repository("r"))],
            new Place("w", Repository: "r"), "builder");

        Assert.Equal(string.Join("; ", doors.Split("; ").Order(StringComparer.Ordinal)), string.Join("; ", profile.Doors.Select(d => $"{d.Key}={d.Value.Kind} {d.Value.Is} {d.Value.Cell}")));
        Assert.Equal(origins, string.Join("; ", profile.Origins.Select(o => $"{o.Key}={o.Value.File} {o.Value.Path}")));
    }

    [Fact]
    public void Every_role_starts_with_the_built_in_doors_which_a_setting_can_refuse_or_redeclare()
    {
        static Profile Of(string role, params string[] parts) =>
            Profile.Resolve(parts.Length == 0 ? [] : [SettingsFile.Read(Host.Wiring.Core, Text(parts), Scope.Machine)], new(), role);
        static string Doors(Profile p) => string.Join("; ", p.Doors.Select(d => $"{d.Key}={d.Value.Kind} {d.Value.Is} {d.Value.Cell}"));

        var fresh = Of("builder");
        Assert.Equal(BuiltIns, Doors(fresh));
        Assert.Empty(fresh.Origins);
        Assert.NotNull(fresh.Doors["status"].Input);
        foreach (var told in (string[])["status", RuntimeProtocol.AskDoor, RuntimeProtocol.HelperDoor]) Assert.False(string.IsNullOrWhiteSpace(fresh.Doors[told].Description));

        const string refused = """ "roles": { "builder": { "doors": { "status": false } } } """;
        Assert.Equal(Cell.Refused, Of("builder", refused).Doors["status"].Cell);
        Assert.Equal("settings/machine.json roles.builder.doors.status", $"{Of("builder", refused).Origins["doors.status"].File} {Of("builder", refused).Origins["doors.status"].Path}");
        Assert.Equal(Cell.Allow, Of("reader", refused).Doors["status"].Cell);

        var described = Of("reader", """ "doors": { "hand_back": { "kind": "act.hand_back@1", "is": "tool", "description": "Return the verdict." } } """);
        Assert.Equal("Return the verdict.", described.Doors["hand_back"].Description);
        Assert.Equal("doors.hand_back", described.Origins["declared.doors.hand_back"].Path);
    }

    [Fact]
    public void An_action_the_starters_hold_is_given_to_a_role_by_its_cell_alone_and_a_files_own_declaration_of_the_name_still_counts()
    {
        static Profile Of(string role, string part) => Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, Text(part), Scope.Machine)], new(), role);

        const string given = """ "roles": { "lead": { "doors": { "split": "allow", "record": "ask" } } } """;
        var lead = Of("lead", given);
        Assert.Equal((Cell.Allow, Cell.Ask), (lead.Doors["split"].Cell, lead.Doors["record"].Cell));
        // The declaration is the one of whoever serves the action, so nobody writes it into a file.
        Assert.Contains("children", lead.Doors["split"].Input.ToString());
        Assert.DoesNotContain("declared.doors.split", lead.Origins.Keys);
        Assert.Equal(Cell.Refused, Of("reader", given).Doors["split"].Cell);
        // What only the person does is offered to no role.
        Assert.DoesNotContain("land", lead.Doors.Keys);

        var own = Of("reader", """ "doors": { "split": { "kind": "act.split@1", "is": "mcp" } } """).Doors["split"];
        Assert.Equal((DoorIs.Mcp, Cell.Allow), (own.Is, own.Cell));
    }

    [Theory]
    [InlineData("", "", "Refused", "Refused")]
    [InlineData(""" "roles": { "lead": { "doors": { "split": "allow" } } } """, "", "Allow roles.lead.doors.split", "Allow roles.lead.doors.split")]
    [InlineData(""" "defaults": { "doors": { "split": "ask" } } """, "", "Ask defaults.doors.split", "Ask defaults.doors.split")]
    [InlineData(""" "roles": { "lead": { "doors": { "split": "allow" } } } """, """ "defaults": { "doors": { "split": false } } """, "Refused defaults.doors.split", "Refused defaults.doors.split")]
    [InlineData(""" "doors": { "split": { "kind": "act.split@1", "is": "mcp" } } """, "", "Allow doors.split", "Allow doors.split")]
    // What a setting says of either stands, wherever it says it.
    [InlineData(""" "defaults": { "doors": { "redirect": false } } """, """ "roles": { "lead": { "doors": { "split": "allow" } } } """, "Refused defaults.doors.redirect", "Allow roles.lead.doors.split")]
    [InlineData(""" "roles": { "lead": { "doors": { "split": false, "stop": "ask" } } } """, "", "Refused roles.lead.doors.split", "Ask roles.lead.doors.stop")]
    [InlineData(""" "doors": { "redirect": { "kind": "act.redirect@1", "is": "mcp" } } """, "", "Allow", "Refused")]
    public void Changing_and_stopping_what_a_role_gave_out_go_as_giving_it_does_until_a_setting_speaks_of_either(string machine, string workspace, string redirect, string stop)
    {
        static string[] Said(string part) => part.Length == 0 ? [] : [part];
        var profile = Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, Text(Said(machine)), Scope.Machine), SettingsFile.Read(Host.Wiring.Core, Text(Said(workspace)), Scope.Workspace("w"))],
            new("w"), "lead");
        string Told(string door) => $"{profile.Doors[door].Cell} {profile.Origins.GetValueOrDefault($"doors.{door}")?.Path}".TrimEnd();
        Assert.Equal((redirect, stop), (Told("redirect"), Told("stop")));
        Assert.Equal(["Refused", "Refused", "Refused", "Refused", "Refused", "Ask"], ((string[])["wait", "board", "learn", "record", "hand_over", "reassign"]).Select(Told));
    }

    [Theory]
    [InlineData(""" "roles": { "builder": { "queues": { "q": true } } } """, "p=work.p@1; q=work.q@1",
        "declared.queues.p=settings/machine.json queues.p; declared.queues.q=settings/machine.json queues.q; queues.p=settings/machine.json roles.builder.queues.p; queues.q=settings/repositories/r.json roles.builder.queues.q")]
    [InlineData(""" "defaults": { "queues": { "p": false, "x": true } }, "roles": { "reviewer": { "queues": { "q": true } } } """, "",
        "declared.queues.p=settings/machine.json queues.p; declared.queues.q=settings/machine.json queues.q")]
    public void A_roles_queues_are_those_its_blocks_serve_that_a_file_of_the_place_declares_with_both_origins(string repository, string queues, string origins)
    {
        var profile = Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, Text(Queues), Scope.Machine), SettingsFile.Read(Host.Wiring.Core, Text(repository), Scope.Repository("r"))],
            new Place("w", Repository: "r"), "builder");

        Assert.Equal(queues, string.Join("; ", profile.Queues.Select(q => $"{q.Key}={q.Value}")));
        Assert.Equal(origins, string.Join("; ", profile.Origins.Where(o => o.Key.Contains("queues.")).Select(o => $"{o.Key}={o.Value.File} {o.Value.Path}")));
    }

    const string Queues = """ "queues": { "p": "work.p@1", "q": "work.q@1" }, "roles": { "builder": { "queues": { "p": true } } } """;

    [Theory]
    [InlineData("work.q@1", null)]
    [InlineData("work.other@1", "settings/workspaces/w.json is refused: queues.q is \"work.other@1\", where \"work.q@1\", as settings/machine.json declares it, is expected")]
    public void A_queue_is_one_name_with_one_kind_so_a_file_declaring_it_with_another_kind_than_another_file_is_refused_naming_both(string kind, string? sentence) =>
        Assert.Equal(sentence, SettingsFile.Read(Host.Wiring.Core, Text($$""" "queues": { "q": "{{kind}}" } """), Scope.Workspace("w")).Clash([SettingsFile.Read(Host.Wiring.Core, Text(Queues), Scope.Machine)]));

    [Theory]
    [InlineData(null, "machine workspaces/w repositories/r")]
    [InlineData(""" "defaults": { "doors": { "k": false } }, "roles": { "builder": { "doors": { "k": "ask" } } } """, "workspaces/w repositories/r")]
    public void Always_is_offered_at_each_scope_of_the_place_where_a_grant_of_the_doors_would_make_them_allow_and_no_narrower_cell_overrides_it(
        string? workspace, string offered)
    {
        List<SettingsFile> files = [SettingsFile.Read(Host.Wiring.Core, Text(""" "doors": { "k": { "kind": "act.k@1", "is": "mcp" } }, "defaults": { "doors": { "k": "ask" } } """), Scope.Machine)];
        if (workspace is not null) files.Add(SettingsFile.Read(Host.Wiring.Core, Text(workspace), Scope.Workspace("w")));

        Assert.Equal(offered, string.Join(" ", Profile.Offered(Host.Wiring.Core, files, new Place("w", Repository: "r"), "builder", ["k"]).Select(s => s.Name)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void False_removes_and_a_narrower_entry_restores(bool restored)
    {
        List<SettingsFile> files =
        [
            SettingsFile.Read(Host.Wiring.Core, Text(Declares, """ "defaults": { "env": { "A": "1", "B": "1" }, "doors": { "d": "allow" } } """), Scope.Machine),
            SettingsFile.Read(Host.Wiring.Core, Text(""" "defaults": { "env": { "A": false }, "doors": { "d": false } } """), Scope.Workspace("w")),
        ];
        if (restored) files.Add(SettingsFile.Read(Host.Wiring.Core, Text(""" "roles": { "builder": { "env": { "A": "2" }, "doors": { "d": "ask" } } } """), Scope.Repository("r")));

        var profile = Profile.Resolve(files, new Place("w", Repository: "r"), "builder");

        Assert.Equal(restored ? "A=2 B=1" : "B=1", string.Join(' ', profile.Env.Select(e => $"{e.Key}={e.Value}")));
        Assert.Equal(restored ? Cell.Ask : Cell.Refused, profile.Doors["d"].Cell);
        Assert.Equal(restored, profile.Origins.ContainsKey("env.A"));
    }

    const string Base = """
        { "version": 1,
          "doors": { "d": { "kind": "act.d@1", "is": "tool" }, "e": { "kind": "act.e@1", "is": "mcp" } },
          "defaults": { "harness": "full", "doors": { "d": "ask" }, "env": { "A": "1", "B": "2" }, "cast": { "provider": "p", "model": "m1" } } }
        """;

    const string Reordered = """
        {
          "defaults": { "cast": { "model": "m1",   "provider": "p" }, "env": { "B": "2", "A": "1" },
                        "doors": { "d": "ask" }, "harness": "full" },
          "doors": { "e": { "is": "mcp", "kind": "act.e@1" },
                     "d": { "kind": "act.d@1", "is": "tool" } },
          "version": 1
        }
        """;

    [Theory]
    [InlineData("\"m1\"", "\"m2\"", false, true)]
    [InlineData("\"cast\":", "\"instructions\": \"Read the plan.\", \"cast\":", false, true)]
    [InlineData("\"is\": \"tool\"", "\"is\": \"tool\", \"description\": \"Read the plan.\"", false, true)]
    [InlineData("\"is\": \"tool\"", "\"is\": \"tool\", \"input\": {\"type\":\"object\"}", false, true)]
    [InlineData("\"cast\":", "\"onLimit\": [\"wait\", \"account\"], \"cast\":", false, true)]
    [InlineData("\"model\":", "\"next\": [{\"provider\":\"q\"}], \"model\":", false, true)]
    [InlineData("\"cast\":", "\"compaction\": { \"retain\": 3 }, \"cast\":", false, true)]
    [InlineData("\"A\": \"1\"", "\"A\": \"3\"", false, true)]
    [InlineData("\"d\": \"ask\"", "\"d\": \"allow\"", true, false)]
    [InlineData("\"full\"", "\"restricted\"", true, false)]
    [InlineData(Base, Reordered, false, false)]
    public void A_change_moves_only_the_hash_that_covers_it_and_order_or_spacing_moves_neither(string from, string to, bool profileMoves, bool givenMoves)
    {
        static Profile Of(string text) => Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine)], new Place(), "builder");
        var changed = Base.Replace(from, to);
        Assert.NotEqual(Base, changed);

        var (before, after) = (Of(Base), Of(changed));

        Assert.Equal((profileMoves, givenMoves), (before.ProfileHash != after.ProfileHash, before.GivenHash != after.GivenHash));
    }

    [Fact]
    public void The_role_replaces_default_instructions_and_a_grant_still_matches_the_kind_and_sort()
    {
        var settings = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "doors": { "d": { "kind": "act.d@1", "is": "tool", "description": "Read", "input": { "type": "object" } } } """,
            """ "defaults": { "instructions": "base", "doors": { "d": "ask" } } """,
            """ "roles": { "builder": { "instructions": "build\nthen test" } } """), Scope.Machine);
        var grant = SettingsFile.Read(Host.Wiring.Core, Text($$""" "roles": { "builder": { {{Declares}} } } """), Scope.Machine, grants: true);
        var profile = Profile.Resolve([settings, grant], new(), "builder");
        var body = Given.Of(1, profile, "revision").ToBody();
        var given = Given.FromBody(body);
        Assert.Equal(Cell.Allow, given.Doors["d"].Cell);
        Assert.Equal("roles.builder.instructions", profile.Origins["instructions"].Path);
        Assert.Equal("build\nthen test", JsonElement.Parse(body).GetProperty("instructions").GetString());
        Assert.Equal(profile.GivenHash, given.GivenHash);
    }

    // Whom a role may hand work to is its setting: each delegate's public description reaches the delegator, never its private
    // instructions, and the session carries the places it may hand to, for Work to hold it to them.
    [Fact]
    public void A_role_s_delegates_reach_its_session_with_their_descriptions_and_not_their_instructions()
    {
        var machine = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "roles": { "writer": { "instructions": "coordinate", "delegates": [ { "role": "events", "workspace": "camp" }, { "role": "helper" } ] }, "helper": { "description": "Checks figures." } } """),
            Scope.Machine);
        var camp = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "roles": { "events": { "description": "Knows when and where an event meets and ends.", "instructions": "private schedule" } } """),
            Scope.Workspace("camp"));
        var profile = Profile.Resolve([machine, camp], new(), "writer");
        Assert.StartsWith("coordinate", profile.Instructions);
        Assert.Contains("events in camp: Knows when and where an event meets and ends.", profile.Instructions);
        Assert.Contains("helper: Checks figures.", profile.Instructions);
        Assert.DoesNotContain("private schedule", profile.Instructions);
        var attrs = Given.Of(1, profile, "revision").ConsumerAttrs("agent", "s", new());
        Assert.Equal(["camp/events", "/helper"], ((Daoris.Kernel.Value.Texts)attrs["delegates"]!).V.ToArray());
        Assert.Equal("Knows when and where an event meets and ends.", Profile.Resolve([machine, camp], new("camp"), "events").Description);
        Assert.Null(Given.Of(1, Profile.Resolve([machine, camp], new("camp"), "events"), "r").ConsumerAttrs("agent", "s", new("camp"))["delegates"]);
    }

    // A role is told it can ask those it may hand work to, unless it was not given the means.
    [Fact]
    public void A_role_that_names_others_is_told_to_ask_them_only_where_it_can()
    {
        static string Told(string doors) => Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, Text(
            $$""" "roles": { "builder": { {{doors}} "delegates": [ { "role": "reviewer" } ] } } """), Scope.Machine)], new(), "builder").Instructions!;
        var consult = Told("");
        Assert.Contains("with ask.", consult);
        Assert.DoesNotContain("split", consult);
        var without = Told(""" "doors": { "ask": false }, """);
        Assert.DoesNotContain("with ask.", without);
        Assert.Contains("- reviewer", without);
    }

    // The contact exists before the first project and later lists only its workspace's publications.
    [Fact]
    public void A_delegate_for_a_workspace_s_projects_lists_its_registered_repositories_and_carries_one_target()
    {
        var machine = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "roles": { "writer": { "delegates": [ { "role": "editor", "workspace": "library", "projects": true }, { "role": "events", "workspace": "camp" } ] } } """),
            Scope.Machine);
        var library = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "roles": { "editor": { "description": "Starts new publications.", "instructions": "Private brief." } } """), Scope.Workspace("library"));
        var first = Profile.Resolve([machine, library], new(), "writer").Instructions;
        Assert.Contains("Starts new publications.", first);
        Assert.DoesNotContain("Private brief.", first);
        var shelf = SettingsFile.Read(Host.Wiring.Core, Text(""" "repositoryFolder": "D:/shelf", "workspace": "library", "roles": { "editor": { "description": "Edits the shelf." } } """),
            Scope.Repository("shelf"));
        var other = SettingsFile.Read(Host.Wiring.Core, Text(""" "repositoryFolder": "D:/other", "workspace": "camp" """), Scope.Repository("other"));
        var profile = Profile.Resolve([machine, shelf, other], new(), "writer");
        Assert.Contains("editor in library on any repository registered there", profile.Instructions);
        Assert.Contains("shelf: Edits the shelf.", profile.Instructions);
        Assert.DoesNotContain("- other", profile.Instructions);
        Assert.DoesNotContain("\"create\": true", profile.Instructions);
        var attrs = Given.Of(1, profile, "revision").ConsumerAttrs("agent", "s", new());
        Assert.Equal([Delegate.ProjectsTarget("library", "editor")!, "camp/events"], ((Daoris.Kernel.Value.Texts)attrs["delegates"]!).V.ToArray());
        Assert.NotEqual(Delegate.ProjectsTarget("library", "editor"), Delegate.Target("library", "editor", "shelf"));
        foreach (var wrong in new[] { """{ "role": "editor", "projects": true }""", """{ "role": "editor", "workspace": "library", "repository": "shelf", "projects": true }""" })
        {
            var refused = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Text(
                $$""" "roles": { "writer": { "delegates": [ {{wrong}} ] } } """), Scope.Machine));
            Assert.Contains("roles.writer.delegates[0]", refused.Message);
        }
    }

    // A delegate's target is one text only because a workspace's name never holds `/`: the first `/` parts the workspace from the role,
    // whatever the role holds, and a `\` before it marks a repository's name. So a setting naming no workspace's or repository's name is refused
    // where it is read, and a part's target that names none has no text to be compared with, so it can never stand for a target the setting allowed.
    [Fact]
    public void A_delegate_s_target_is_its_workspace_s_name_then_its_role_and_a_name_no_workspace_bears_is_refused()
    {
        var machine = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "roles": { "writer": { "delegates": [ { "role": "events/lead", "workspace": "garden" } ] } } """), Scope.Machine);
        var attrs = Given.Of(1, Profile.Resolve([machine], new(), "writer"), "r").ConsumerAttrs("agent", "s", new());
        var allowed = ((Daoris.Kernel.Value.Texts)attrs["delegates"]!).V;
        Assert.Equal(["garden/events/lead"], allowed.ToArray());
        Assert.Equal("garden/events/lead", Delegate.Target("garden", "events/lead"));
        Assert.DoesNotContain(Delegate.Target("garden/events", "lead"), allowed);
        Assert.Null(Delegate.Target("garden/events", "lead"));
        Assert.Null(Delegate.Target("garden\\events", "lead"));
        Assert.Null(Delegate.Target("", "lead"));
        Assert.Null(Delegate.Target("w.grants", "lead"));
        Assert.Null(Delegate.Target("garden", ""));
        Assert.Equal("/lead", Delegate.Target(null, "lead"));
        foreach (var named in new[] { "garden/events", "", "w.grants" })
        {
            var refused = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Text(
                $$""" "roles": { "writer": { "delegates": [ { "role": "lead", "workspace": "{{named}}" } ] } } """), Scope.Machine));
            Assert.Contains("roles.writer.delegates[0].workspace", refused.Message);
            Assert.Null(Delegate.Target("garden", "lead", named));
            refused = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Text(
                $$""" "roles": { "writer": { "delegates": [ { "role": "lead", "repository": "{{named}}" } ] } } """), Scope.Machine));
            Assert.Contains("roles.writer.delegates[0].repository", refused.Message);
        }
        // A repository's target is never a workspace's, nor another repository's, even where a role holds `/` or `\`.
        (string? Workspace, string Role, string? Repository)[] targets =
        [
            (null, "lead", null), ("garden", "lead", null), ("garden", "events/lead", null), ("garden", "lead", "events"), ("garden", "events", "lead"),
            (null, "lead", "garden"), (null, "garden/lead", null), ("garden", "lead", "garden"), ("garden", "\\events/lead", null), (null, "garden\\events/lead", null),
        ];
        Assert.Equal(targets.Length, targets.Select(t => Delegate.Target(t.Workspace, t.Role, t.Repository)).OfType<string>().Distinct().Count());
        Assert.Equal(Delegate.Target("garden", "lead"), Delegate.Target("garden", "lead", null));
    }

    // A role can hand work into a repository as well as to a workspace. The delegate names the repository; it works at the workspace it names,
    // else at the repository's registration's (Work opens it there), never the delegator's. The delegator reads the role's duty where the
    // receiver works, the repository's file included, and its session carries the target Work compares a repository part with.
    [Fact]
    public void A_delegate_in_a_repository_works_at_its_registration_s_workspace_and_its_duty_is_read_where_it_works()
    {
        var machine = SettingsFile.Read(Host.Wiring.Core, Text(
            """ "roles": { "lead": { "delegates": [ { "role": "builder", "repository": "garden" }, { "role": "builder", "repository": "garden", "workspace": "camp" }, { "role": "events" } ] } } """),
            Scope.Machine);
        var garden = SettingsFile.Read(Host.Wiring.Core, Text(""" "repositoryFolder": "/work/garden", "workspace": "orchard" """,
            """ "roles": { "builder": { "description": "Updates the site's pages.", "instructions": "private build steps" } } """), Scope.Repository("garden"));
        var camp = SettingsFile.Read(Host.Wiring.Core, Text(""" "roles": { "events": { "description": "Confirms the rain route." } } """), Scope.Workspace("camp"));
        var profile = Profile.Resolve([machine, garden, camp], new("camp"), "lead");

        Assert.Equal([new Delegate("builder", "orchard", "garden"), new Delegate("builder", "camp", "garden"), new Delegate("events", "camp")],
            profile.Delegates.ToArray());
        var lines = profile.Instructions!.Split('\n');
        Assert.Contains(lines, l => l.Contains("orchard") && l.Contains("garden") && l.Contains("Updates the site's pages."));
        Assert.Contains(lines, l => l.Contains("camp") && l.Contains("garden") && l.Contains("Updates the site's pages."));
        Assert.Contains(lines, l => l.Contains("events in camp") && !l.Contains("garden") && l.Contains("Confirms the rain route."));
        Assert.DoesNotContain("private build steps", profile.Instructions);
        var attrs = Given.Of(1, profile, "r").ConsumerAttrs("agent", "s", new("camp"));
        Assert.Equal([Delegate.Target("orchard", "builder", "garden")!, Delegate.Target("camp", "builder", "garden")!, Delegate.Target("camp", "events")!],
            ((Daoris.Kernel.Value.Texts)attrs["delegates"]!).V.ToArray());

        // An unregistered repository has no registration to say its workspace, so its delegate works at the unnamed one, as Work's open would.
        var unregistered = Profile.Resolve([machine, camp], new("camp"), "lead");
        Assert.Equal(new Delegate("builder", null, "garden"), unregistered.Delegates[0]);
    }

    // Whether a role may take a reader's fix back once is its own setting, off by default, kept with its origin and carried in the
    // prepare reply Runtime reads, so the session that runs is the one that holds it. A nearer file can turn it off.
    [Fact]
    public void A_role_s_reviseOnce_is_off_by_default_and_reaches_the_given_its_session_runs_with()
    {
        var machine = SettingsFile.Read(Host.Wiring.Core, Text(""" "roles": { "writer": { "reviseOnce": true }, "helper": {} } """), Scope.Machine);
        var camp = SettingsFile.Read(Host.Wiring.Core, Text(""" "roles": { "writer": { "reviseOnce": false } } """), Scope.Workspace("camp"));
        var profile = Profile.Resolve([machine, camp], new(), "writer");
        Assert.True(profile.ReviseOnce);
        Assert.Equal("roles.writer.reviseOnce", profile.Origins["reviseOnce"].Path);
        Assert.True(Given.FromBody(Given.Of(1, profile, "r").ToBody()).ReviseOnce);
        Assert.False(Given.FromBody(Given.Of(1, Profile.Resolve([machine, camp], new("camp"), "writer"), "r").ToBody()).ReviseOnce);
        Assert.False(Given.FromBody(Given.Of(1, Profile.Resolve([machine, camp], new(), "helper"), "r").ToBody()).ReviseOnce);
        Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Text(""" "roles": { "writer": { "reviseOnce": "yes" } } """), Scope.Machine));
    }

    [Fact]
    public void A_door_compares_by_its_schema_across_independent_reads()
    {
        var text = Text(""" "doors":{"d":{"kind":"act.*","is":"tool","input":{"required":["brief"]}}} """);
        static Door Read(string file) => SettingsFile.Read(Host.Wiring.Core, file, Scope.Machine).Doors["d"];
        var first = Read(text);
        var again = Read(text);
        Assert.True(first == again);
        Assert.Equal(first.GetHashCode(), again.GetHashCode());
        var changed = Read(text.Replace("brief", "task"));
        Assert.NotEqual(first, changed);
        Assert.Equal(first.Permission, changed.Permission);
    }

    [Fact]
    public void An_implicit_object_type_reaches_the_provider_and_only_defaults_at_the_root()
    {
        var text = Text(""" "doors":{"d":{"kind":"act.*","is":"tool","input":{"properties":{"x":{"enum":[1]}}}}} """);
        var profile = Profile.Resolve([SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine)], new(), "builder");
        var given = Given.FromBody(Given.Of(1, profile, "revision").ToBody());
        var door = given.OfferedDoors().Single(d => d.Key == "d").Value;
        Assert.Equal("object", door.Input!.Value.GetProperty("type").GetString());
        door.ValidateInput(JsonElement.Parse("""{"x":1}"""));
        Assert.Throws<JsonException>(() => door.ValidateInput(JsonElement.Parse("""{"x":0}""")));
        Assert.Throws<JsonException>(() => door.ValidateInput(JsonElement.Parse("[]")));
        Assert.Equal(profile.GivenHash, given.GivenHash);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"type":"string"}""")]
    [InlineData("""{"type":["object"]}""")]
    [InlineData("""{"type":"object","properties":{"count":{"type":"bogus"}}}""")]
    [InlineData("""{"type":"object","required":"count"}""")]
    [InlineData("""{"properties":{"parts":{"$ref":"#"}}}""")]
    [InlineData("""{"items":{"$dynamicRef":"#missing"}}""")]
    [InlineData("""{"description":"\uD800"}""")]
    [InlineData("""{"items":{"minLength":-1}}""")]
    [InlineData("""{"maxLength":15e-1}""")]
    [InlineData("""{"required":["a","a"]}""")]
    [InlineData("""{"required":[true]}""")]
    [InlineData("""{"additionalProperties":{}}""")]
    [InlineData("""{"properties":{"x":42}}""")]
    [InlineData("""{"enum":[]}""")]
    [InlineData("""{"minimum":"0"}""")]
    [InlineData("""{"description":1}""")]
    [InlineData("""{"type":"object","properties":{"count":{},"count":{}}}""")]
    public void Invalid_argument_schemas_are_refused_at_the_declaration(string schema)
    {
        var text = Text($$""" "doors": { "d": { "kind": "act.d@1", "is": "tool", "input": {{schema}} } } """);
        var why = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine));
        Assert.Contains("doors.d.input", why.Message);
        Assert.Contains("schema", why.Message);
    }

    [Fact]
    public void An_unsupported_keyword_names_the_nested_schema_that_uses_it()
    {
        var text = Text(""" "doors":{"d":{"kind":"act.*","is":"tool","input":{"properties":{"part":{"items":{"pattern":"x"}}}}}} """);
        var why = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine));
        Assert.Contains("doors.d.input", why.Message);
        Assert.Contains("part", why.Message);
        Assert.Contains("pattern", why.Message);
    }

    [Theory]
    [InlineData("""{"type":"integer"}""", "10e-1", "15.0e-1")]
    [InlineData("""{"type":"integer"}""", "-0.00e-999", "1.00000000000000000000000000001")]
    [InlineData("""{"type":"number","minimum":-1e-1000}""", "-10e-1001", "-1.01e-1000")]
    [InlineData("""{"maximum":1e9999999999}""", "10e9999999998", "2e9999999999")]
    [InlineData("""{"enum":[1e9999999999]}""", "10e9999999998", "1e9999999998")]
    [InlineData("""{"enum":[1,10e-1]}""", "1.0", "2")]
    [InlineData("""{"minimum":123456789012345678901234567891}""", "123456789012345678901234567891", "123456789012345678901234567890")]
    [InlineData("""{"enum":[{"a":[1e-999,"x"],"b":true}]}""", """{"b":true,"a":[10e-1000,"x"]}""", """{"a":[0,"x"],"b":true}""")]
    [InlineData("""{"type":"string","description":"one character","minLength":10e-1,"maxLength":1}""", "\"🌱\"", "\"🌱a\"")]
    [InlineData("""{"type":"boolean","enum":[false]}""", "false", "true")]
    [InlineData("""{"type":"null"}""", "null", "false")]
    public void Arguments_are_judged_by_value_without_rounding_or_counting_utf16_units(string rule, string valid, string invalid)
    {
        var schema = JsonElement.Parse($$"""{"type":"object","properties":{"x":{{rule}}} }""");
        var door = new Door("act.d@1", DoorIs.Tool, Cell.Allow) { Input = schema };
        void Check(string value) => door.ValidateInput(JsonElement.Parse($$"""{"x":{{value}} }"""));
        Check(valid);
        Assert.Contains("x", Assert.Throws<JsonException>(() => Check(invalid)).Message);
    }

    [Fact]
    public void Repeated_argument_fields_are_each_checked_against_their_schema()
    {
        var door = new Door("act.d@1", DoorIs.Tool, Cell.Allow)
            { Input = JsonElement.Parse("""{"properties":{"x":{"type":"number"}}}""") };
        door.ValidateInput(JsonElement.Parse("""{"x":1,"x":2}"""));
        Assert.Throws<JsonException>(() => door.ValidateInput(JsonElement.Parse("""{"x":false,"x":2}""")));
    }

    [Theory]
    [InlineData("""[{"name":"day"}]""", "accounts.p[0].env")]
    [InlineData("""[{"env":{}}]""", "accounts.p[0].name")]
    [InlineData("""[{"name":"day","env":{},"enabled":"no"}]""", "accounts.p[0].enabled")]
    [InlineData("""[{"name":"day","env":{}},{"name":"day","env":{}}]""", "accounts.p[1].name")]
    public void A_machine_account_needs_a_distinct_name_an_environment_and_a_boolean_when_enabled_is_set(string list, string key) =>
        Assert.Contains(key, Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Text($$""" "accounts": { "p": {{list}} } """), Scope.Machine)).Message);

    [Fact]
    public void A_companions_picture_is_kept_when_the_person_supplies_an_original()
    {
        var original = "data:image/png;base64," + Convert.ToBase64String(new byte[321 * 1024]);
        Assert.Equal(original, WithPicture(original).Companions["c"].Avatar);
    }

    static SettingsFile WithPicture(string avatar) =>
        SettingsFile.Read(Host.Wiring.Core, Text($$""" "companions": { "c": { "name": "n", "avatar": "{{avatar}}" } } """), Scope.Machine);

    [Theory]
    [InlineData("https://example.com/a.png")]
    [InlineData("data:image/svg+xml;base64,AAAA")]
    [InlineData("data:image/png;base64,")]
    [InlineData("data:image/png;base64,?AAA")]
    public void A_companions_picture_is_refused_without_echoing_its_data(string avatar)
    {
        var refusal = Assert.Throws<FormatException>(() => WithPicture(avatar)).Message;
        Assert.Contains("companions.c.avatar", refusal);
        Assert.True(refusal.Length < 200, refusal);
    }

    [Theory]
    [InlineData("""{ "shell": "bash", "version": 2 }""", false, "settings/workspaces/w.json is refused: version is 2, where 1 is expected")]
    [InlineData("""{ "version": 1, "defaults": { "harness": "full", "harness": "restricted" } }""", false,
        "settings/workspaces/w.json is refused: it holds defaults.harness twice, where each key once is expected")]
    [InlineData("""{ "version": 1, "defaults": { "shell": "bash" } }""", false,
        "settings/workspaces/w.json is refused: it holds defaults.shell, where harness, doors, askSeconds, env, cast, compaction, queues, onLimit, instructions, description, delegates, reviseOnce or setup is expected")]
    [InlineData("""{ "version": 1, "defaults": { "instructions": false } }""", false,
        "settings/workspaces/w.json is refused: defaults.instructions is false, where a text is expected")]
    [InlineData("""{ "version": 1, "accounts": { "p": [] } }""", false,
        "settings/workspaces/w.json is refused: it holds accounts, where version, defaults, roles, doors, queues, plugins, outsideRules or regulars is expected")]
    [InlineData("""{ "version": 1, "regulars": { "c-1": { "doors": {} } } }""", false,
        "settings/workspaces/w.json is refused: it holds regulars.c-1.doors, where role or for is expected")]
    [InlineData("""{ "version": 1, "defaults": { "onLimit": ["wait", "retry"] } }""", false,
        "settings/workspaces/w.json is refused: defaults.onLimit[1] is \"retry\", where \"account\", \"agent\", \"wait\" or \"stop\" is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "onLimit": [] } } }""", false,
        "settings/workspaces/w.json is refused: roles.builder.onLimit is empty, where at least one step is expected")]
    [InlineData("""{ "version": 1, "defaults": { "cast": { "next": [{ "model": "small" }] } } }""", false,
        "settings/workspaces/w.json is refused: defaults.cast.next[0].provider is missing, where a text is expected")]
    [InlineData("""{ "version": 1, "defaults": { "compaction": { "threshold": 101 } } }""", false,
        "settings/workspaces/w.json is refused: defaults.compaction.threshold is 101, where an integer from 1 to 100 is expected")]
    [InlineData("""{ "version": 1, "defaults": { "askSeconds": 0 } }""", false,
        "settings/workspaces/w.json is refused: defaults.askSeconds is 0, where an integer from 1 to 86400 is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "compaction": { "cast": { "model": "small" } } } } }""", false,
        "settings/workspaces/w.json is refused: roles.builder.compaction.cast.provider is missing, where a text is expected")]
    [InlineData("""{ "version": 1, "defaults": { "compaction": { "cast": { "provider": "p", "account": "other" } } } }""", false,
        "settings/workspaces/w.json is refused: it holds defaults.compaction.cast.account, where provider, model or effort is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "doors": { "d": true } } } }""", false,
        "settings/workspaces/w.json is refused: roles.builder.doors.d is true, where false, \"ask\" or \"allow\" is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "harness": "restricted" } } }""", true,
        "settings/workspaces/w.grants.json is refused: it holds roles.builder.harness, where doors is expected")]
    [InlineData("{ \"version\": 1,\n  \"defaults\": }", false, "settings/workspaces/w.json is refused: it does not parse at line 2, where JSON is expected")]
    [InlineData("""{ "version": 1, "doors": { "d": { "address": "tools", "kind": "tool.*", "is": "tool" } } }""", false,
        "settings/workspaces/w.json is refused: it holds doors.d.address, where kind, is, description or input is expected")]
    [InlineData("""{ "version": 1, "doors": { "d": { "kind":"act.d@1", "is":"tool", "description":3 } } }""", false,
        "settings/workspaces/w.json is refused: doors.d.description is 3, where a text is expected")]
    [InlineData("""{ "version": 1, "doors": { "d": { "kind": "", "is": "tool" } } }""", false,
        "settings/workspaces/w.json is refused: doors.d.kind is \"\", where a kind or a glob is expected")]
    [InlineData("""{ "version": 1, "queues": { "q": "" } }""", false, "settings/workspaces/w.json is refused: queues.q is \"\", where a kind or a glob is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "queues": { "q": "yes" } } } }""", false,
        "settings/workspaces/w.json is refused: roles.builder.queues.q is \"yes\", where true or false is expected")]
    public void A_file_the_shape_does_not_hold_is_refused_with_one_sentence(string text, bool grants, string sentence) =>
        Assert.Equal(sentence, Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Workspace("w"), grants)).Message);

    [Fact]
    public void Undecodable_names_and_values_refuse_the_file()
    {
        foreach (var text in new[]
        {
            """{"version":1,"roles":{"\uD800":{}}}""",
            """{"version":1,"roles":{"builder":{"doors":{"d":{"kind":"\uDC00","is":"tool"}}}}}""",
            Text(" \"roles\": { \"\uD800\": {} }"),
        })
            Assert.Contains(Scope.Machine.File(true), Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine, grants: true)).Message);
    }

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF }, null)]
    [InlineData(new byte[] { 0xFF }, "settings/workspaces/w.json is refused: it holds bytes that are not UTF-8, where UTF-8 is expected")]
    public void A_files_bytes_are_read_as_UTF_8_a_BOM_dropped_first_and_bytes_that_are_not_UTF_8_refused_with_one_sentence(byte[] before, string? sentence) =>
        Assert.Equal(sentence, Record.Exception(() => SettingsFile.Read(Host.Wiring.Core, [.. before, .. Encoding.UTF8.GetBytes(Text())], Scope.Workspace("w")))?.Message);

    [Theory]
    [InlineData("machine", "settings/machine.json")]
    [InlineData("rooms/m", "settings/rooms/m.json")]
    [InlineData("rooms/w/m.grants", "settings/rooms/w/m.grants.json")]
    [InlineData("workspaces/w/m", "it names no scope")]
    [InlineData("machine.grants", "settings/machine.grants.json")]
    [InlineData(null, "it names no scope")]
    public void A_write_names_a_scopes_file_or_its_grants_and_a_name_no_scope_has_is_refused(string? name, string named) =>
        Assert.Contains(named, Record.Exception(() => Scope.Named(name))?.Message ?? Scope.Named(name));

    const string Good = """{ "version": 1 }""", Edited = """{ "version": 1, "roles": { "builder": {} } }""";

    [Theory]
    [InlineData(null, null, Edited, null)]
    [InlineData(Good, Good, Edited, null)]
    [InlineData(Good, null, Edited, "stale")]
    [InlineData(null, Good, Edited, "stale")]
    [InlineData(Good, Good, """{ "version": 1, "roles": [] }""", "unread")]
    public void A_write_replaces_only_the_files_bytes_now_naming_their_hash_where_it_does_not_and_only_with_a_text_a_files_read_takes(
        string? now, string? replaced, string text, string? refused)
    {
        var why = Record.Exception(() => SettingsFile.Replacing(Host.Wiring.Core, text, Scope.Machine.File(grants: false), replaced is null ? "" : Rig.Sha(replaced),
            now is null ? null : Encoding.UTF8.GetBytes(now)))?.Message;

        if (refused is null) Assert.Null(why);
        else Assert.Contains(refused == "unread" ? Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, text, Scope.Machine)).Message : now is null ? "no file" : Rig.Sha(now), why);
    }
}
