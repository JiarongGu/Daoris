using System.Text;
using System.Text.Json;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

/// <summary>An installed plugin is one registration in the settings folder. It gives its tools wherever no nearer scope turns it off.</summary>
public sealed class PluginTests
{
    const string File = "settings/plugins/tidy.json", Tool = "plugin.tidy.search";
    const string Input = """{"type":"object","title":"Search","properties":{"text":{"anyOf":[{"type":"string"},{"type":"null"}],"default":null}},"$schema":"https://json-schema.org/draft/2020-12/schema"}""";
    const string Tidy = $$$$"""
        {"version":1,"plugin":{"title":"Tidy notes","enabled":true,"package":{"folder":"/plugins/tidy","options":{"depth":3}}},
         "doors":{"{{{{Tool}}}}":{"kind":"act.{{{{Tool}}}}@1","is":"plugin","description":"Search the notes","input":{{{{Input}}}}},
                  "plugin.tidy.erase":{"kind":"act.plugin.tidy.erase@1","is":"plugin","description":"Erase a note","input":{"type":"object"}}},
         "defaults":{"doors":{"plugin.tidy.erase":"ask"}}}
        """;

    static string Machine(string plugins = "{}") =>
        """{"version":1,"plugins":@,"roles":{"reader":{"doors":{"plugin.tidy.search":false}}}}""".Replace("@", plugins);

    static async Task<Given> At(Rig rig, string where = "repository=garden", string role = "writer") =>
        Given.FromBody((await rig.Served(Explain, $"role={role} {where}")).Body);

    [Fact]
    public async Task Its_tools_reach_every_place_as_written_with_the_ordinary_permissions_over_them()
    {
        await using var rig = await Rig.WithSettings((File, Tidy), ("settings/machine.json", Machine()));
        var given = await At(rig);
        var door = given.Doors[Tool];
        Assert.Equal(("act.plugin.tidy.search@1", DoorIs.Plugin, "Search the notes"), (door.Kind, door.Is, door.Description));
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(Input), door.Input!.Value));
        door.ValidateInput(JsonElement.Parse("""{"text":7,"more":true}""")); // Its own program checks the arguments.
        Assert.Throws<JsonException>(() => door.ValidateInput(JsonElement.Parse("[]")));
        Assert.Equal((Cell.Allow, Cell.Ask), (given.Effective![Tool], given.Effective["plugin.tidy.erase"]));
        Assert.Equal(new Origin(File, $"doors.{Tool}"), given.Origins![$"declared.doors.{Tool}"]);
        Assert.Equal(Cell.Refused, (await At(rig, "", "reader")).Doors[Tool].Cell);
    }

    [Theory]
    [InlineData("{}", "{}", true, true)]
    [InlineData("""{"tidy":false}""", "{}", false, false)]
    [InlineData("""{"tidy":false}""", """{"tidy":true}""", true, false)]
    [InlineData("{}", """{"tidy":false}""", false, true)]
    [InlineData("""{"gone":false}""", "{}", true, true)]
    public async Task The_nearest_scope_that_names_it_turns_it_on_or_off(string machine, string garden, bool here, bool elsewhere)
    {
        await using var rig = await Rig.WithSettings((File, Tidy), ("settings/machine.json", Machine(machine)),
            ("settings/repositories/garden.json", $$"""{"version":1,"plugins":{{garden}}}"""));
        Assert.Equal(here, (await At(rig)).Doors.ContainsKey(Tool));
        Assert.Equal(elsewhere, (await At(rig, "repository=studio")).Doors.ContainsKey(Tool));
    }

    [Fact]
    public async Task One_that_starts_off_waits_for_a_scope_to_turn_it_on()
    {
        await using var rig = await Rig.WithSettings((File, Tidy.Replace("\"enabled\":true", "\"enabled\":false")),
            ("settings/repositories/garden.json", """{"version":1,"plugins":{"tidy":true}}"""));
        Assert.Contains(Tool, (await At(rig)).Doors.Keys);
        Assert.DoesNotContain(Tool, (await At(rig, "repository=studio")).Doors.Keys);
    }

    [Fact]
    public async Task Installing_turning_off_and_removing_are_writes_that_tell_the_registrations_and_reach_a_live_session()
    {
        await using var rig = await Rig.WithSettings(("settings/machine.json", Machine()));
        async Task<JsonElement> Written(string attrs, string body)
        {
            var answer = await rig.Served(Write, attrs, body);
            Assert.True(answer.Kind == ConfigurationService.Written, answer.Text);
            return JsonElement.Parse((await rig.Told()).Body).GetProperty("plugins");
        }
        var plugin = Assert.Single((await Written("scope=plugins/tidy", Tidy)).EnumerateArray());
        Assert.Equal(("tidy", "Tidy notes", "/plugins/tidy"), (plugin.GetProperty("id").GetString(), plugin.GetProperty("title").GetString(),
            plugin.GetProperty("package").GetProperty("folder").GetString()));
        var live = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=writer")).Body);
        Assert.Contains(Tool, live.Doors.Keys);
        await using var agent = rig.Kernel.Attach(live.Consumer!.Value);
        Assert.Equal(1, rig.Sets());

        Assert.Single((await Written($"scope=machine replaces={Rig.Sha(Machine())}", Machine("""{"tidy":false}"""))).EnumerateArray());
        Assert.DoesNotContain(Tool, (await At(rig)).Doors.Keys);
        Assert.Equal(Refused, (await rig.Served(Write, "scope=plugins/tidy", "")).Kind); // Another edit came between.
        Assert.Empty((await Written($"scope=plugins/tidy replaces={Rig.Sha(Tidy)}", "")).EnumerateArray());
        Assert.Null(await rig.OnDisk(File));
        var machine = await rig.Served(Write, $"scope=machine replaces={Rig.Sha(Machine("""{"tidy":false}"""))}", "");
        Assert.Equal(Refused, machine.Kind); // Only a plugin's registration can be removed.
    }

    [Fact]
    public async Task A_start_tells_what_is_installed_and_a_registration_is_no_scope_to_choose()
    {
        await using var rig = await Rig.WithSettings((File, Tidy), ("settings/machine.json", Machine("""{"tidy":false}""")));
        var loaded = rig.Record().Single(m => m.Message.Kind == ConfigurationService.Loaded).Message;
        Assert.Equal("tidy", Assert.Single(JsonElement.Parse(loaded.Body).GetProperty("plugins").EnumerateArray()).GetProperty("id").GetString());
        var read = ScopeReading.FromBody((await rig.Served(ReadScope, "scope=machine")).Body);
        Assert.DoesNotContain(read.Scopes, group => group.Choices.Any(choice => choice.File == File));
        var row = Assert.Single(read.Settings, setting => setting.Key == "plugins.tidy");
        Assert.Equal(("false", true), (row.Effective.Value, row.Modified));
        Assert.Equal(["plugins", "tidy"], row.Path);
        Assert.Equal(["true", "false"], row.Choices);
        Assert.DoesNotContain(read.Settings, setting => setting.Key == $"doors.{Tool}"); // Its declarations are not a scope's to edit.
    }

    [Theory]
    [InlineData("plugin.tidy.", "plugin.other.", "plugin.other.erase")]
    [InlineData("\"is\":\"plugin\"", "\"is\":\"tool\"", "search")]
    [InlineData("\"defaults\"", "\"roles\"", "roles")]
    [InlineData("\"enabled\":true", "\"enabled\":1", "enabled")]
    [InlineData("\"title\":\"Tidy notes\",", "", "title")]
    [InlineData("\"input\":{\"type\":\"object\"}", "\"input\":{\"type\":\"array\"}", "input")]
    public void A_registration_declares_only_its_own_tools(string from, string to, string named)
    {
        var why = Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Tidy.Replace(from, to), Scope.Of(File)!.Value.Scope));
        Assert.Contains(named, why.Message);
    }

    [Theory]
    [InlineData("""{"plugins":{"tidy":{"command":["pick"]}}}""", "plugins.tidy")]
    [InlineData("""{"plugins":{"a b":true}}""", "a b")]
    public void A_scope_only_turns_a_plugin_on_or_off(string fields, string named) => Assert.Contains(named, Assert.Throws<FormatException>(() =>
        SettingsFile.Read(Host.Wiring.Core, """{"version":1,""" + fields[1..], Scope.Machine)).Message);
}
