using Xunit;

namespace Daoris.Configuration.Tests;

/// <summary>A role that may hand work to any of the person's projects, for a request that belongs to none (#6443).</summary>
public sealed class AnyProjectTests
{
    static SettingsFile File(string body, Scope scope) => SettingsFile.Read(Host.Wiring.Core, $$"""{ "version": 1, {{body}} }""", scope);

    [Fact]
    public void A_delegate_for_any_project_carries_one_target_and_lists_the_workspaces_and_repositories_there_are()
    {
        var machine = File(""" "roles": { "writer": { "delegates": [ { "role": "editor", "projects": "any" }, { "role": "keeper", "projects": "any" } ] }, "editor": { "description": "Edits pages." } } """, Scope.Machine);
        var first = Profile.Resolve([machine], new(), "writer").Instructions!;
        Assert.Contains("editor in any project", first);
        Assert.Contains("none yet", first);
        Assert.DoesNotContain("\"create\": true", first);
        var grant = File(""" "doors": { "split": { "kind": "act.split@1", "is": "tool" } } """, Scope.Workspace("desk"));
        var hands = Profile.Resolve([machine, grant], new("desk"), "writer").Instructions!;
        Assert.Contains("with split", hands);
        Assert.Contains("\"create\": true", hands);

        SettingsFile[] files =
        [
            machine,
            File(""" "roles": { "editor": { "description": "Knows the camp." } } """, Scope.Workspace("camp")),
            File(""" "repositoryFolder": "D:/shelf", "workspace": "library", "roles": { "editor": { "description": "Edits the shelf.", "instructions": "Private brief." } } """, Scope.Repository("shelf")),
            File(""" "repositoryFolder": "D:/loose" """, Scope.Repository("loose")),
        ];
        var profile = Profile.Resolve(files, new(), "writer");
        foreach (var said in (string[])["- editor in any project: Edits pages.", "- camp; editor: Knows the camp.", "- library", "- loose", "- shelf in library; editor: Edits the shelf."])
            Assert.Contains(said, profile.Instructions!.Split('\n'));
        Assert.DoesNotContain("Private brief.", profile.Instructions);
        // Two roles reach them and they are listed once.
        Assert.Equal(2, profile.Instructions!.Split("- shelf in library").Length);
        var attrs = Given.Of(1, profile, "revision").ConsumerAttrs("agent", "s", new());
        var target = ((Daoris.Kernel.Value.Texts)attrs["delegates"]!).V[0];
        Assert.Equal(Delegate.ProjectsTarget(null, "editor"), target);
        // No place spells it: neither the sender's own, nor a workspace's projects.
        Assert.DoesNotContain(target, new[] { Delegate.Target(null, "editor"), Delegate.ProjectsTarget("camp", "editor"), Delegate.Target("camp", "editor", "shelf") });
    }

    [Theory]
    [InlineData("""{ "role": "editor", "workspace": "library", "projects": "any" }""")]
    [InlineData("""{ "role": "editor", "repository": "shelf", "projects": "any" }""")]
    [InlineData("""{ "role": "editor", "projects": "all" }""")]
    public void Any_project_names_no_place_and_no_other_word_stands_for_it(string wrong) =>
        Assert.Contains("roles.writer.delegates[0]", Assert.Throws<FormatException>(() =>
            File($$""" "roles": { "writer": { "delegates": [ {{wrong}} ] } } """, Scope.Machine)).Message);
}
