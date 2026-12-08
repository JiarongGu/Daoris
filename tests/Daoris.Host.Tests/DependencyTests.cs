using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Host.Tests;

public partial class ViewsTests
{
    static Repo Registered(Home home, string name, params (string File, string Text)[] files)
    {
        var repo = home.NewRepo(name);
        CommitFiles(repo, files);
        new Daoris.Host.Home(home.Folder).AddRepository(name, repo.Folder);
        return repo;
    }

    static string CommitFiles(Repo repo, params (string File, string Text)[] files)
    {
        foreach (var (file, text) in files)
        {
            var path = Path.Combine(repo.Folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        repo.Git("add", "-A");
        repo.Git("commit", "--allow-empty", "-qm", "map fixture");
        return repo.Git("rev-parse", "HEAD").Trim();
    }

    static (Repo App, Repo Library) Linked(Home home) => (
        Registered(home, "app", ("package.json", "{\n  \"dependencies\": { \"shared\": \"1\", \"outside\": \"2\" }\n}")),
        Registered(home, "lib", ("lib/package.json", "{\n  \"name\": \"shared\"\n}")));

    static string IdOf(JsonNode row) => (string)row["id"]!;
    static JsonNode DetailOf(JsonNode row) => row["detail"]!["words"]!;
    static IEnumerable<JsonNode> Members(JsonNode page, string id)
    {
        var parent = Row(page, id);
        Assert.NotNull(parent);
        return parent["children"]!.AsArray().Select(c => Assert.IsAssignableFrom<JsonNode>(Row(page, (string)c!)));
    }

    static async Task<JsonNode> DependenciesAsync(Page page, string repository)
    {
        await page.Runtime.PressAsync(["map", "refresh"], page.Runtime.OwnerSurface.Root, Patience.Token);
        return await page.OpenShowingAsync($"repository/{repository}", "coverage once read", r => IdOf(r) == $"map/{repository}/coverage" && DetailOf(r)["args"] is not null);
    }

    [Theory]
    [InlineData("app", "uses", "lib")]
    [InlineData("lib", "used-by", "app")]
    public async Task A_dependency_row_names_the_other_repository_surface_rung_and_freshness(string repo, string direction, string other)
    {
        using var home = new Home();
        Linked(home);
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, repo);

        var edge = Assert.Single(Members(shown, $"map/{repo}/{direction}"));
        var detail = DetailOf(edge);
        Assert.Equal(other, (string?)edge["title"]!["authored"]);
        Assert.Equal(("package", "npm/shared"), ((string?)detail["args"]!["kind"], (string?)detail["args"]!["key"]));
        Assert.Equal("map.rung.resolved", (string?)detail["parts"]!["rung"]!["key"]);
        Assert.Equal("map.freshness.fresh", (string?)detail["parts"]!["freshness"]!["key"]);
    }

    [Fact]
    public async Task An_unmatched_consume_has_a_row_of_its_own()
    {
        using var home = new Home();
        Linked(home);
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");

        var missing = Assert.Single(Members(shown, "map/app/unmatched"));
        Assert.Equal("npm/outside", (string?)missing["title"]!["words"]!["args"]!["key"]);
    }

    [Fact]
    public async Task An_ambiguous_consume_names_its_candidates_without_joining_them()
    {
        using var home = new Home();
        Linked(home);
        Registered(home, "alternative", ("package.json", "{\"name\":\"shared\"}"));
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");

        var ambiguous = Assert.Single(Members(shown, "map/app/ambiguous"));
        Assert.Equal("npm/shared", (string?)ambiguous["title"]!["words"]!["args"]!["key"]);
        Assert.Equal("alternative\u001flib", (string?)DetailOf(ambiguous)["args"]!["candidates"]);
        Assert.Empty(Members(shown, "map/app/uses"));
    }

    [Fact]
    public async Task Coverage_shows_the_commit_readers_and_which_files_were_skipped_unhandled_or_unreadable()
    {
        using var home = new Home();
        var repo = Registered(home, "app", ("package.json", "{}"), ("broken/package.json", "not JSON"), ("vendor/example/package.json", "{}"));
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");

        Assert.Equal(repo.Git("rev-parse", "HEAD").Trim(), (string?)DetailOf(Row(shown, "map/app/coverage")!)["args"]!["commit"]);
        var lines = Members(shown, "map/app/coverage").Select(r => r["title"]!["words"]!).ToList();
        JsonNode Args(string key) => Assert.Single(lines, w => (string?)w["key"] == $"map.coverage.{key}")["args"]!;
        Assert.Equal(("npm", "1"), ((string?)Args("reader")["reader"], (string?)Args("reader")["count"]));
        Assert.Equal("1", (string?)Args("skipped")["count"]);
        Assert.Equal(".txt", (string?)Args("unread")["type"]);
        Assert.Equal("broken/package.json", (string?)Args("unreadable")["path"]);
    }

    [Fact]
    public async Task The_edge_detail_names_both_halves_with_relative_evidence_at_the_commit_read()
    {
        using var home = new Home();
        var (app, library) = Linked(home);
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");
        var edge = Assert.Single(Members(shown, "map/app/uses"));

        void EvidenceAt(string side, Repo repo, string path)
        {
            var evidence = Assert.Single(Members(shown, $"{IdOf(edge)}/{side}"));
            var where = evidence["title"]!["words"]!["args"]!;
            var detail = DetailOf(evidence);
            Assert.Equal((path, "2"), ((string?)where["path"], (string?)where["line"]));
            Assert.Equal(repo.Git("rev-parse", "HEAD").Trim(), (string?)detail["args"]!["commit"]);
            Assert.Equal("npm", (string?)detail["parts"]!["source"]!["args"]!["reader"]);
            Assert.Equal("map.freshness.fresh", (string?)detail["parts"]!["freshness"]!["key"]);
        }
        EvidenceAt("consumes", app, "package.json");
        EvidenceAt("provides", library, "lib/package.json");
        Assert.DoesNotContain(library.Folder, shown.ToJsonString());
    }

    [Fact]
    public async Task Pressing_add_writes_an_edge_and_answers_what_was_added()
    {
        using var home = new Home();
        Linked(home);
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");
        var form = Row(shown, "map/app/add");
        Assert.NotNull(form);
        Assert.True((bool)form["form"]!["required"]!);

        var reply = await page.PressAsync(IdOf(form), "add", new { repo = "repository/lib", kind = "map-kind/config", key = "routes", reason = "read at start" });

        Assert.Null(reply["refusal"]);
        Assert.Equal("map.done.add", (string?)reply["notice"]!["words"]!["key"]);
        Assert.Equal(("map.edge.added", "actor.root"), ((string?)DetailOf(reply["row"]!)["key"], (string?)DetailOf(reply["row"]!)["parts"]!["by"]!["key"]));
        var withEdge = await page.OpenShowingAsync("repository/app", (string)reply["made"]!);
        var history = Assert.Single(Members(withEdge, $"{reply["made"]}/history"));
        Assert.Equal("read at start", (string?)history["detail"]!["authored"]);
    }

    [Theory]
    [InlineData("suppress", "map.status.suppressed", "map.rung.resolved")]
    [InlineData("pin", null, "map.rung.pinned")]
    [InlineData("restore", null, "map.rung.resolved")]
    public async Task Pressing_a_correction_answers_and_preserves_the_owners_history(string act, string? status, string rung)
    {
        using var home = new Home();
        Linked(home);
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");
        var edge = Assert.Single(Members(shown, "map/app/uses"));
        var id = IdOf(edge);
        if (act == "restore") Assert.Null((await page.PressAsync($"{id}/correct", "suppress", new { reason = "still checking" }))["refusal"]);

        var reply = await page.PressAsync($"{id}/correct", act, new { reason = "owner's correction" });

        Assert.Null(reply["refusal"]);
        Assert.Equal($"map.done.{act}", (string?)reply["notice"]!["words"]!["key"]);
        var detail = DetailOf(reply["row"]!);
        Assert.Equal(status, (string?)detail["parts"]!["status"]?["key"]);
        Assert.Equal(act == "pin" ? "map.edge.pinned" : status is null ? "map.edge.detail" : "map.edge.corrected", (string?)detail["key"]);
        Assert.Equal(rung, (string?)detail["parts"]!["rung"]!["key"]);
        var corrected = await page.OpenShowingAsync("repository/app", "correction history", r => IdOf(r).StartsWith($"{id}/history/", StringComparison.Ordinal) && (string?)r["detail"]?["authored"] == "owner's correction");
        var history = Members(corrected, $"{id}/history").ToList();
        Assert.Equal(act == "restore" ? new[] { "still checking", "owner's correction" } : ["owner's correction"], history.Select(r => (string?)r["detail"]!["authored"]));
        Assert.Equal("actor.root", (string?)history.Last()["title"]!["words"]!["parts"]!["by"]!["key"]);
    }

    [Fact]
    public async Task Refreshing_one_repository_through_its_press_updates_its_coverage_and_edges()
    {
        using var home = new Home();
        var (app, library) = Linked(home);
        await using var page = new Page(home);
        var before = await DependenciesAsync(page, "lib");
        Assert.Single(Members(before, "map/lib/used-by"));
        CommitFiles(app, ("package.json", "{\"dependencies\":{\"renamed\":\"1\"}}"));
        var tip = CommitFiles(library, ("lib/package.json", "{\"name\":\"renamed\"}"));

        var reply = await page.PressAsync("map/lib", "refresh", new { });

        Assert.Null(reply["refusal"]);
        Assert.Equal("map.done.refresh", (string?)reply["notice"]!["words"]!["key"]);
        var after = await page.OpenShowingAsync("repository/lib", "the new coverage", r => IdOf(r) == "map/lib/coverage" && (string?)DetailOf(r)["args"]?["commit"] == tip);
        Assert.Empty(Members(after, "map/lib/used-by"));
    }

    [Fact]
    public async Task A_failed_repository_read_shows_its_reason_in_coverage()
    {
        using var home = new Home();
        var repo = Registered(home, "app");
        repo.Git("branch", "-m", "main", "moved");
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "app");

        var coverage = Row(shown, "map/app/coverage");
        Assert.NotNull(coverage);
        var why = (string?)DetailOf(coverage)["args"]?["why"];
        Assert.Contains("has no branch main", why);
        Assert.DoesNotContain(repo.Folder, why);
        var reply = await page.PressAsync("map/app", "refresh", new { });
        Assert.Null(reply["refusal"]);
        Assert.True((bool)reply["notice"]!["failed"]!);
        Assert.Equal(why, (string?)reply["notice"]!["words"]!["args"]!["why"]);
    }

    [Fact]
    public async Task A_declared_kind_matches_across_repositories_and_is_a_choice_when_adding_an_edge()
    {
        using var home = new Home();
        Registered(home, "game", ("daoris.json", """{"consumes":[{"kind":"asset","key":"terrain"}]}"""));
        var engine = Registered(home, "engine", ("daoris.json", """{"map":{"kinds":["asset","save"]},"provides":[{"kind":"asset","key":"terrain"}]}"""));
        File.WriteAllText(Path.Combine(engine.Folder, "daoris.json"), "{}");   // the committed declaration is the one read
        await using var page = new Page(home);
        var shown = await DependenciesAsync(page, "game");

        var edge = Assert.Single(Members(shown, "map/game/uses"));
        Assert.Equal(("engine", "asset"), ((string?)edge["title"]!["authored"], (string?)DetailOf(edge)["args"]!["kind"]));
        var kinds = Row(shown, "map/game/add")!["form"]!["fields"]!.AsArray().Single(f => (string?)f!["field"] == "kind")!["choices"]!.AsArray();
        Assert.Contains(kinds, k => (string?)k == "map-kind/package");
        Assert.Contains(kinds, k => (string?)k == "map-kind/save");
        var added = await page.PressAsync("map/game/add", "add", new { repo = "repository/engine", kind = "map-kind/save", key = "player", reason = "read on load" });
        Assert.Null(added["refusal"]);
        Assert.Equal("save", (string?)DetailOf(added["row"]!)["args"]!["kind"]);
    }
}
