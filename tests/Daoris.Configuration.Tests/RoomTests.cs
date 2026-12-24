using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

// A room is a workspace's: the two names together say which one, wherever a place is kept, read or set.
public sealed class RoomTests
{
    const string Machine = $"{Scope.Folder}/machine.json";

    static string Asks(int seconds) => $$"""{"version":1,"defaults":{"askSeconds":{{seconds}} } }""";

    static async Task<Given> Prepared(Rig rig, string place) => Given.FromBody((await rig.Served(Prepare, $"session=s{place.Length}{place[^1]} attempt=1 role=builder {place}")).Body);

    [Fact]
    public async Task Rooms_of_one_name_in_two_workspaces_each_have_their_own_settings_and_a_place_says_which_it_is()
    {
        await using var rig = await Rig.WithSettings((Machine, Asks(10)), ("settings/workspaces/garden.json", Asks(20)),
            ("settings/rooms/garden/beds.json", Asks(30)), ("settings/rooms/lake/beds.json", Asks(40)), ("settings/rooms/beds.json", Asks(50)));

        Assert.Equal(30, (await Prepared(rig, "workspace=garden room=beds")).AskSeconds);
        Assert.Equal(40, (await Prepared(rig, "workspace=lake room=beds")).AskSeconds);
        Assert.Equal(20, (await Prepared(rig, "workspace=garden room=paths")).AskSeconds);
        Assert.Equal(50, (await Prepared(rig, "room=beds")).AskSeconds);

        foreach (var place in new Place[] { new("garden", Room: "beds"), new("lake", Room: "beds"), new(Room: "beds"), new("garden", Repository: "site") })
            Assert.Equal(place, Place.FromNames(place.Names));
        Assert.NotEqual(new Place("garden", Room: "beds").Names, new Place("lake", Room: "beds").Names);
    }

    [Theory]
    [InlineData("workspace=garden room=a/b")]
    [InlineData("workspace=a/b room=beds")]
    [InlineData("workspace=garden room=x.grants")]
    public async Task A_name_that_could_be_read_as_another_room_is_refused(string place)
    {
        await using var rig = await Rig.WithSettings();
        Assert.Equal(Refused, (await rig.Served(Prepare, $"session=s attempt=1 role=builder {place}")).Kind);
    }

    // The window opens a room by its workspace and name, and lists the ones with settings under the workspace each is in.
    [Fact]
    public async Task Settings_open_the_room_of_the_workspace_named_and_say_whose_each_one_is()
    {
        await using var rig = await Rig.WithSettings((Machine, Asks(10)), ("settings/rooms/lake/beds.json", Asks(40)));
        foreach (var asked in new[] { "scopeKind=room name=beds workspace=garden", "scope=rooms/beds workspace=garden", "scope=rooms/garden/beds" })
        {
            var read = JsonNode.Parse((await rig.Served(ReadScope, asked)).Body)!;
            Assert.Equal(("rooms/garden/beds", "beds", "garden", "garden"),
                ((string?)read["selected"]!["id"], (string?)read["selected"]!["name"], (string?)read["selected"]!["workspace"], (string?)read["workspace"]));
            Assert.Equal(["garden", "lake"], read["workspaces"]!.AsArray().Select(w => (string?)w));
            var rooms = read["scopes"]!.AsArray().Single(s => (string?)s!["kind"] == "room")!["choices"]!.AsArray();
            Assert.Equal([("garden", "beds"), ("lake", "beds")], rooms.Select(r => ((string)r!["workspace"]!, (string)r["name"]!)));
        }
        Assert.Equal(Written, (await rig.Served(Write, "scope=rooms/garden/beds", Asks(30))).Kind);
        Assert.Equal(30, (await Prepared(rig, "workspace=garden room=beds")).AskSeconds);
        Assert.Equal(40, (await Prepared(rig, "workspace=lake room=beds")).AskSeconds);
    }

    // Whoever works in a room, in a conversation too, is told which it is and where its earlier work is found.
    [Fact]
    public async Task A_role_that_reads_the_record_is_told_the_room_it_works_in()
    {
        await using var rig = await Rig.WithSettings((Machine, """
            {"version":1,"doors":{"record":{"kind":"act.record@1","is":"tool"}},"roles":{"builder":{"instructions":"Write plainly."},"mute":{"doors":{"record":false}}}}
            """));
        async Task<string?> Told(string role, string place) => Given.FromBody((await rig.Served(Prepare, $"session={role}{place.Length} attempt=1 role={role} {place}")).Body).Instructions;
        var told = await Told("builder", "workspace=garden room=beds");
        Assert.StartsWith("Write plainly.\n\n", told);
        Assert.Contains("room beds of garden", told);
        Assert.Equal("Write plainly.", await Told("builder", "workspace=garden"));
        Assert.Null(await Told("mute", "workspace=garden room=beds"));
    }

    [Fact]
    public async Task A_delegate_may_be_one_room_which_its_duty_there_and_its_grant_name_alone()
    {
        static string Team(string delegates) => $$"""{"version":1,"roles":{"lead":{"delegates":[{{delegates}}]},"guide":{"description":"Shows people round."} } }""";
        await using var rig = await Rig.WithSettings((Machine, Team("""{"role":"guide","workspace":"garden","room":"beds"}""")),
            ("settings/rooms/garden/beds.json", """{"version":1,"roles":{"guide":{"description":"Knows the beds."}}}"""));
        var given = Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=lead workspace=lake")).Body);
        Assert.Contains("guide in room beds of garden: Knows the beds.", given.Instructions);
        var carried = Assert.IsType<Value.Texts>(Assert.Single(rig.Opened()).Attrs["delegates"]).V;
        Assert.Equal("guide in room beds of garden", Delegate.Reads(Assert.Single(carried)));
        Assert.DoesNotContain(Delegate.Target("garden", "guide")!, carried);

        foreach (var bad in new[] { """{"role":"guide","workspace":"garden","room":"a/b"}""", """{"role":"guide","room":"beds","repository":"site"}""",
            """{"role":"guide","workspace":"garden","room":"beds","projects":true}""" })
            Assert.Contains("room", Assert.Throws<FormatException>(() => SettingsFile.Read(Host.Wiring.Core, Team(bad), Scope.Machine)).Message);
    }
}
