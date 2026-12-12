using Xunit;

namespace Daoris.Configuration.Tests;

public sealed class SettingsTests
{
    const string Declares = """ "doors": { "d": { "address": "tools", "kind": "tool.run@1", "is": "tool" } } """;

    static string Text(params string[] parts) => "{ \"version\": 1" + string.Concat(parts.Select(p => ", " + p)) + " }";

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
        var layers = Layers(room ? Scope.Room("r") : Scope.Repository("r"))[..count];
        var files = layers.GroupBy(l => (l.Scope, l.Grants)).Select(g =>
        {
            var parts = g.Select(l => Sets(l.Block, l.Grants ? "allow" : "ask")).ToList();
            if (g.Key == (Scope.Machine, false)) parts.Add(Declares);
            return SettingsFile.Read(Text([.. parts]), g.Key.Scope, g.Key.Grants);
        });
        var elsewhere = SettingsFile.Read(Text(""" "defaults": { "harness": "restricted" } """), Scope.Workspace("v"));

        var profile = Profile.Resolve([elsewhere, .. files.Reverse()], room ? new Place("w", Room: "r") : new Place("w", Repository: "r"), "builder");

        var last = layers[^1];
        Assert.Equal(new Origin(last.Scope.File(last.Grants), last.Block + ".doors.d"), profile.Origins["doors.d"]);
        Assert.Equal(last.Grants ? Cell.Allow : Cell.Ask, profile.Doors["d"].Cell);
        Assert.Equal(Harness.Full, profile.Harness);
    }

    [Theory]
    [InlineData(""" "doors": { "d": { "address": "mcp", "kind": "mcp.call@1", "is": "mcp" } } """, "d=mcp mcp.call@1 Mcp Allow",
        "declared.d=settings/repositories/r.json doors.d")]
    [InlineData(""" "defaults": { "doors": { "x": "ask" } } """, "d=tools tool.run@1 Tool Allow", "declared.d=settings/machine.json doors.d")]
    public void The_doors_are_the_declared_ones_each_as_its_narrowest_declaration_says_with_that_declarations_origin(string repository, string doors, string origins)
    {
        var profile = Profile.Resolve([SettingsFile.Read(Text(Declares), Scope.Machine), SettingsFile.Read(Text(repository), Scope.Repository("r"))],
            new Place("w", Repository: "r"), "builder");

        Assert.Equal(doors, string.Join("; ", profile.Doors.Select(d => $"{d.Key}={d.Value.Address} {d.Value.Kind} {d.Value.Is} {d.Value.Cell}")));
        Assert.Equal(origins, string.Join("; ", profile.Origins.Select(o => $"{o.Key}={o.Value.File} {o.Value.Path}")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void False_removes_and_a_narrower_entry_restores(bool restored)
    {
        List<SettingsFile> files =
        [
            SettingsFile.Read(Text(Declares, """ "defaults": { "env": { "A": "1", "B": "1" }, "doors": { "d": "allow" } } """), Scope.Machine),
            SettingsFile.Read(Text(""" "defaults": { "env": { "A": false }, "doors": { "d": false } } """), Scope.Workspace("w")),
        ];
        if (restored) files.Add(SettingsFile.Read(Text(""" "roles": { "builder": { "env": { "A": "2" }, "doors": { "d": "ask" } } } """), Scope.Repository("r")));

        var profile = Profile.Resolve(files, new Place("w", Repository: "r"), "builder");

        Assert.Equal(restored ? "A=2 B=1" : "B=1", string.Join(' ', profile.Env.Select(e => $"{e.Key}={e.Value}")));
        Assert.Equal(restored ? Cell.Ask : Cell.Refused, profile.Doors["d"].Cell);
        Assert.Equal(restored, profile.Origins.ContainsKey("env.A"));
    }

    [Fact]
    public void Before_all_the_harness_is_full_every_declared_door_allowed_and_nothing_in_env()
    {
        var profile = Profile.Resolve([
            SettingsFile.Read(Text(Declares), Scope.Machine),
            SettingsFile.Read(Text(""" "doors": { "e": { "address": "mcp", "kind": "mcp.call@1", "is": "mcp" } } """), Scope.Workspace("w")),
        ], new Place("w"), "builder");

        Assert.Equal(Harness.Full, profile.Harness);
        Assert.Equal(new Dictionary<string, Door> { ["d"] = new("tools", "tool.run@1", DoorIs.Tool, Cell.Allow), ["e"] = new("mcp", "mcp.call@1", DoorIs.Mcp, Cell.Allow) },
            profile.Doors);
        Assert.Empty(profile.Env);
        Assert.Equal(new Cast(), profile.Cast);
        Assert.All(profile.Origins.Keys, key => Assert.StartsWith("declared.", key));
    }

    const string Base = """
        { "version": 1,
          "doors": { "d": { "address": "tools", "kind": "tool.run@1", "is": "tool" }, "e": { "address": "mcp", "kind": "mcp.call@1", "is": "mcp" } },
          "defaults": { "harness": "full", "doors": { "d": "ask" }, "env": { "A": "1", "B": "2" }, "cast": { "provider": "p", "model": "m1" } } }
        """;

    const string Reordered = """
        {
          "defaults": { "cast": { "model": "m1",   "provider": "p" }, "env": { "B": "2", "A": "1" },
                        "doors": { "d": "ask" }, "harness": "full" },
          "doors": { "e": { "is": "mcp", "kind": "mcp.call@1", "address": "mcp" },
                     "d": { "kind": "tool.run@1", "address": "tools", "is": "tool" } },
          "version": 1
        }
        """;

    [Theory]
    [InlineData("\"m1\"", "\"m2\"", false, true)]
    [InlineData("\"A\": \"1\"", "\"A\": \"3\"", false, true)]
    [InlineData("\"d\": \"ask\"", "\"d\": \"allow\"", true, false)]
    [InlineData("\"full\"", "\"restricted\"", true, false)]
    [InlineData(Base, Reordered, false, false)]
    public void A_change_moves_only_the_hash_that_covers_it_and_order_or_spacing_moves_neither(string from, string to, bool profileMoves, bool givenMoves)
    {
        static Profile Of(string text) => Profile.Resolve([SettingsFile.Read(text, Scope.Machine)], new Place(), "builder");
        var changed = Base.Replace(from, to);
        Assert.NotEqual(Base, changed);

        var (before, after) = (Of(Base), Of(changed));

        Assert.Equal((profileMoves, givenMoves), (before.ProfileHash != after.ProfileHash, before.GivenHash != after.GivenHash));
    }

    [Theory]
    [InlineData("""{ "shell": "bash", "version": 2 }""", false, "settings/workspaces/w.json is refused: version is 2, where 1 is expected")]
    [InlineData("""{ "version": 1, "defaults": { "harness": "full", "harness": "restricted" } }""", false,
        "settings/workspaces/w.json is refused: it holds defaults.harness twice, where each key once is expected")]
    [InlineData("""{ "version": 1, "defaults": { "shell": "bash" } }""", false,
        "settings/workspaces/w.json is refused: it holds defaults.shell, where harness, doors, env or cast is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "doors": { "d": true } } } }""", false,
        "settings/workspaces/w.json is refused: roles.builder.doors.d is true, where false, \"ask\" or \"allow\" is expected")]
    [InlineData("""{ "version": 1, "roles": { "builder": { "harness": "restricted" } } }""", true,
        "settings/workspaces/w.grants.json is refused: it holds roles.builder.harness, where doors is expected")]
    [InlineData("{ \"version\": 1,\n  \"defaults\": }", false, "settings/workspaces/w.json is refused: it does not parse at line 2, where JSON is expected")]
    [InlineData("""{ "version": 1, "doors": { "d": { "address": "tools", "kind": "tool.*", "is": "tool" } } }""", false,
        "settings/workspaces/w.json is refused: it holds doors.d.address, where kind or is is expected")]
    public void A_file_the_shape_does_not_hold_is_refused_with_one_sentence(string text, bool grants, string sentence) =>
        Assert.Equal(sentence, Assert.Throws<FormatException>(() => SettingsFile.Read(text, Scope.Workspace("w"), grants)).Message);

    [Fact]
    public void A_scope_named_as_a_grants_file_is_refused_with_one_sentence() =>
        Assert.Equal("the name r.grants is refused: it is a grants file's, where a name not ending .grants is expected",
            Assert.Throws<ArgumentException>(() => Scope.Repository("r.grants")).Message);
}
