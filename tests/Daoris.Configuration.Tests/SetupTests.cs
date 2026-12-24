using System.Collections.Immutable;
using Xunit;
using static Daoris.Configuration.SetupPart;

namespace Daoris.Configuration.Tests;

/// <summary>What a role's sessions bring of the setup its maker's program already has (note 117).</summary>
public sealed class SetupTests
{
    static SettingsFile File(string text, Scope? scope = null) =>
        SettingsFile.Read(Host.Wiring.Core, $$"""{ "version": 1, {{text}} }""", scope ?? Scope.Machine);

    static Given Given(string? role, params SettingsFile[] files) =>
        Configuration.Given.Of(null, Profile.Resolve(files, new("w"), role), "");

    static void Brings(ImmutableArray<SetupPart> actual, params SetupPart[] expected) => Assert.Equal(expected, actual);

    [Fact]
    public void A_role_nobody_set_brings_the_persons_own_setup_and_what_a_project_only_says()
    {
        var given = Given("builder");
        Brings(given.Setup.Personal, Instructions, Skills, SetupPart.Plugins, Mcp, Settings);
        // A project's servers, plugins and settings start programs. The person says yes to those first.
        Brings(given.Setup.Project, Instructions, Skills);
    }

    [Fact]
    public void Each_place_is_chosen_by_itself_and_the_nearest_choice_replaces_the_whole_list()
    {
        var files = new[]
        {
            File(""" "defaults": { "setup": { "personal": ["instructions", "mcp"], "project": ["mcp"] } }, "roles": { "builder": { "setup": { "personal": [] } } } """),
            File(""" "defaults": { "setup": { "project": ["skills", "settings"] } } """, Scope.Workspace("w")),
        };
        var profile = Profile.Resolve(files, new("w"), "builder");
        Brings(profile.Setup.Personal);
        Brings(profile.Setup.Project, Skills, Settings);
        Assert.Equal(new("settings/machine.json", "roles.builder.setup.personal"), profile.Origins["setup.personal"]);
        Assert.Equal(new("settings/workspaces/w.json", "defaults.setup.project"), profile.Origins["setup.project"]);
        Brings(Given(null, files).Setup.Personal, Instructions, Mcp);
    }

    [Theory]
    [InlineData("""{ "personal": ["login"] }""", "defaults.setup.personal[0]")]
    [InlineData("""{ "personal": "all" }""", "defaults.setup.personal")]
    [InlineData("""{ "team": [] }""", "defaults.setup.team")]
    public void A_part_nobody_can_bring_is_refused_where_it_stands(string setup, string at) =>
        Assert.Contains(at, Assert.Throws<FormatException>(() => File($$""" "defaults": { "setup": {{setup}} } """)).Message);

    [Fact]
    public void A_reader_brings_only_what_its_own_role_names_and_never_what_runs()
    {
        var shared = File(""" "defaults": { "setup": { "personal": ["instructions"], "project": ["instructions", "skills"] } } """);
        var plain = Given("reviewer", shared).ReaderSetup;
        Brings(plain.Personal);
        Brings(plain.Project);
        var chosen = Given("reviewer", shared, File(""" "roles": { "reviewer": { "setup": { "project": ["mcp", "skills", "settings"] } } } """, Scope.Workspace("w"))).ReaderSetup;
        Brings(chosen.Personal);
        Brings(chosen.Project, Skills);
    }

    [Fact]
    public void The_choice_is_part_of_what_an_attempt_is_given_and_survives_the_reply()
    {
        var before = Given("builder");
        var after = Given("builder", File(""" "defaults": { "setup": { "personal": ["skills"] } } """));
        Assert.NotEqual(before.GivenHash, after.GivenHash);
        var read = Configuration.Given.FromBody(after.ToBody());
        Brings(read.Setup.Personal, Skills);
        Assert.Equal(after.GivenHash, read.GivenHash);
        Assert.Equal("""["skills"]""", after.Values()["setup.personal"].GetRawText());
    }
}
