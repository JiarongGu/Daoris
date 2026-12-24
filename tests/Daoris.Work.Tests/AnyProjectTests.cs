using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Testing;
using Xunit;

namespace Daoris.Work.Tests;

// A request that belongs to no project can still send its parts to one: a workspace alone, a registered repository, or one made for it (#6443).
public sealed partial class BoardTests
{
    // A place left out is absent from the call, never null.
    static JsonElement Named(object part) => JsonSerializer.SerializeToElement(part, new JsonSerializerOptions
        { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });

    [Fact]
    public async Task A_request_of_no_project_hands_parts_to_any_project_and_starts_a_new_one_in_a_named_workspace()
    {
        await config.DeclareAndJoinAsync("config", [ConfigurationService.Write], 1, FakeClock.Lease, until: until);
        await RegisterSite();
        var task = await Leading();
        await using var lead = await Lead("lead", Daoris.Configuration.Delegate.ProjectsTarget(null, "builder")!,
            Daoris.Configuration.Delegate.ProjectsTarget(null, "events")!);
        static object Part(string role, string? workspace = null, string? repository = null, bool create = false) =>
            Named(new { title = "一份", brief = Page + repository + workspace, role, workspace, repository, create });
        async Task<string> Refused(object part) =>
            (await Ask("split", new { task, children = new[] { part } }, from: lead, refused: true)).GetString()!;

        // The role is still the one the setting names, a repository keeps the workspace it is registered in, and a new one needs a workspace and a usable name.
        Assert.Contains("builder in any project", await Refused(Part("rides", "valley")));
        await Refused(Part("builder", "camp", "site"));
        await Refused(Part("builder", "web", "..", true));
        Assert.Contains("workspace", await Refused(Part("builder", null, "notes", true)));
        Assert.Contains("site", await Refused(Part("builder", "web", "sight")));

        async Task<string[]> Handed(params object[] parts) =>
            [.. (await Ask("split", new { task, children = parts }, from: lead)).EnumerateArray().Select(Id)];
        string[] ids = await Handed(Part("builder", "library", "notes", true));
        var init = (await Take(copies, CopiesService.Init)).Message.Message;
        Assert.Equal(("notes", "library"), (init.Subject, init.Text));
        ids = [.. ids, .. await Handed(Part("events", "camp"), Part("builder", null, "site"), Part("builder", null, "lib"))];
        var places = new List<(string?, string?, string?)>();
        foreach (var id in ids)
        {
            var part = await Ask("status", new { task = id });
            string? Given(string key) => part.TryGetProperty(key, out var value) && value.GetString() is { Length: > 0 } name ? name : null;
            places.Add((Given("workspace"), Given("repository"), Given("parent")));
        }
        Assert.Equal([("library", "notes", task), ("camp", null, task), ("web", "site", task), (null, "lib", task)], places);
    }

    // The person needs no setting to start a project, only a place and a name for it.
    [Fact]
    public async Task The_person_hands_a_part_to_a_new_repository_in_the_workspace_they_name()
    {
        await RegisterSite();
        var task = await Leading();
        static object Part(string? workspace, string repository, bool create = true) =>
            Named(new { title = "新页", brief = Page, role = "builder", workspace, repository, create });
        async Task<string> Refused(object part) =>
            (await Ask("split", new { task, children = new[] { part } }, seat: "desktop", refused: true)).GetString()!;
        Assert.Contains("workspace", await Refused(Part(null, "notes")));
        await Refused(Part("web", ".."));
        Assert.Contains("site", await Refused(Part("web", "sight", create: false)));
        await Ask("split", new { task, children = new[] { Part("web", "notes") } }, seat: "desktop");
        var init = await Take(copies, CopiesService.Init);
        Assert.Equal(("notes", "web"), (init.Message.Message.Subject, init.Message.Message.Text));
    }
}
