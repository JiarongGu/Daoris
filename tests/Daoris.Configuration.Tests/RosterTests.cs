using Daoris.Kernel;
using Xunit;

namespace Daoris.Configuration.Tests;

/// <summary>Who works where and as what (note 170): one roster, told as a role starts and looked up while it works.</summary>
public sealed class RosterTests
{
    static SettingsFile File(string body, Scope scope) => SettingsFile.Read(Host.Wiring.Core, $$"""{ "version": 1, {{body}} }""", scope);

    static SettingsFile Machine(string delegates) => File($$"""
        "companions": { "c-1": { "name": "Wren", "instructions": "Listens first.\nThen writes." }, "c-2": { "name": "Fern", "instructions": "Quick to answer." }, "c-3": { "name": "Moss", "instructions": "Counts twice." } },
        "roles": { "lead": { "delegates": [{{delegates}}] }, "editor": { "description": "Edits pages." } }
        """, Scope.Machine);

    const string Anywhere = """{ "role": "editor", "projects": "any" }""";

    static readonly SettingsFile Garden = File(""" "regulars": { "c-1": { "role": "lead" }, "c-2": { "role": "editor", "for": "Keeps the plant list" } } """, Scope.Workspace("garden"));
    static readonly SettingsFile Beds = File(""" "regulars": { "c-1": { "role": "editor", "for": "Names the beds" }, "c-2": false } """, Scope.Room("beds", "garden"));
    static readonly SettingsFile Site = File(""" "repositoryFolder": "D:/site", "workspace": "web", "roles": { "editor": { "description": "Knows the site." } }, "regulars": { "c-2": { "role": "editor" } } """, Scope.Repository("site"));
    static readonly SettingsFile Lake = File(""" "regulars": { "c-2": { "role": "editor", "for": "Meets visitors" } } """, Scope.Workspace("lake"));

    static string Asked(Place at, params SettingsFile[] files) =>
        Mate.Listed(new Consumer(2, 1, Given.Of(1, Profile.Resolve(files, at, "lead"), "r").ConsumerAttrs("agent", "s", at), default));

    static string Told(Place at, params SettingsFile[] files) => Profile.Resolve(files, at, "lead").Instructions!;

    static int Times(string text, string said) => text.Split(said).Length - 1;

    [Fact]
    public void Someone_given_another_project_later_is_found_there_with_what_they_do_and_gone_again_when_taken_out()
    {
        var here = new Place("garden");
        Assert.DoesNotContain("lake", Asked(here, Machine(Anywhere), Garden, Beds, Site));

        var now = Asked(here, Machine(Anywhere), Garden, Beds, Site, Lake);
        Assert.Contains("\n  - in lake, usually editor: Meets visitors", now);
        // Each place has its own word on the same one, and says where the workspace's does not hold.
        Assert.Contains("- Wren, companion c-1, usually lead: Listens first.\n  - in room beds of garden, usually editor: Names the beds", now);
        Assert.Contains("- Fern, companion c-2, usually editor: Keeps the plant list\n  - not in room beds of garden", now);
        Assert.Contains("\n  - in repository site of web, usually editor", now);
        // Where nobody said what for, the role's duty at that place does.
        Assert.Contains("- editor in repository site of web: Knows the site.", now);
        Assert.Contains("- Moss, companion c-3: Counts twice.", now.Split("Others")[1]);
        Assert.All(["Wren", "Fern", "Moss"], name => Assert.Equal(1, Times(now, name)));
        Assert.Contains("editor in any project", now);

        // From the room the same people stand the other way round.
        var room = Asked(new("garden", Room: "beds"), Machine(Anywhere), Garden, Beds).Split("Others");
        Assert.Contains("- Wren, companion c-1, usually editor: Names the beds\n  - in garden, usually lead", room[0]);
        Assert.Contains("- Fern, companion c-2: Quick to answer.\n  - in garden, usually editor: Keeps the plant list\n  - not in room beds of garden", room[1]);

        // The role's reach is told as it is now too.
        Assert.DoesNotContain("any project", Asked(here, Machine(""), Garden, Beds, Site, Lake));
    }

    [Fact]
    public void A_role_starts_with_the_same_roster_as_far_as_its_parts_can_go_and_hears_of_each_one_once()
    {
        var here = new Place("garden");
        var told = Told(here, Machine(Anywhere), Garden, Beds, Site, Lake);
        Assert.Contains("- Fern, companion c-2, usually editor: Keeps the plant list\n  - not in room beds of garden\n  - in repository site of web, usually editor\n  - in lake, usually editor: Meets visitors", told);
        Assert.Equal(1, Times(told, "companion c-2"));
        Assert.DoesNotContain("Moss", told);
        Assert.DoesNotContain("split", told);
        Assert.DoesNotContain("may hand work", Asked(here, Machine(Anywhere), Garden, Beds));

        // A delegate in one workspace reaches its rooms, and no other project.
        var near = Told(here, Machine("""{ "role": "editor", "workspace": "garden" }"""), Garden, Beds, Site, Lake);
        Assert.Contains("in room beds of garden, usually editor: Names the beds", near);
        Assert.DoesNotContain("Meets visitors", near);

        // Whoever is taken out of the one room a part can go to is not offered for it. Whoever the workspace names is.
        var room = Told(new("reed"), Machine("""{ "role": "editor", "workspace": "garden", "room": "beds" }"""), Garden, Beds, Lake);
        Assert.Contains("Wren", room);
        Assert.DoesNotContain("Fern", room);
        Assert.Contains("Fern", Told(new("reed"), Machine("""{ "role": "editor", "workspace": "garden", "room": "paths" }"""), Garden, Beds, Lake));
    }
}
