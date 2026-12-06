using Daoris.Kernel;
using Xunit;
using static Daoris.Map.Tests.Workspace;

namespace Daoris.Map.Tests;

public class MapTests
{
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;

    static async Task<(Workspace Space, RepositoryMap Map)> WebStack()
    {
        var space = new Workspace();
        Cases.WebStack(space);
        var map = space.Open();
        await map.RefreshAllAsync(Bound);
        return (space, map);
    }

    static string[] Say(IReadOnlyDictionary<string, int> counts) => [.. counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key} {c.Value}")];

    static EdgeKey Key(string consumer, string provider, string kind, string key) => new(Id(consumer), Id(provider), new Surface(kind, key));

    [Fact]
    public async Task Halves_are_joined_by_kind_and_key_into_edges_from_consumer_to_provider_each_with_both_halves_evidence()
    {
        var (space, map) = await WebStack();
        using var _ = space;

        var uses = await map.UsesAsync(Id("web"), Bound);
        var usedBy = await map.UsedByAsync(Id("api"), Bound);

        Assert.Equal(["api api Shop API", "api package npm/@shop/client"], uses.Select(e => $"{e.Key.Provider.Value} {e.Key.Surface.Kind} {e.Key.Surface.Key}"));
        Assert.Equal(["infra", "web", "web"], usedBy.Select(e => e.Key.Consumer.Value).Order());
        var package = Assert.Single(await map.BetweenAsync(Id("web"), Id("api"), Bound), e => e.Key.Surface.Kind == "package");
        var (consumed, provided) = (Assert.Single(package.Consumed), Assert.Single(package.Provided));
        Assert.Equal((Id("web"), "package.json", 4, space.Blob("web", "package.json"), "npm", false), (consumed.Repo, consumed.Path, consumed.Line, consumed.Blob, consumed.Source, consumed.Stale));
        Assert.Equal((Id("api"), "package.json", 2, space.Blob("api", "package.json"), "npm"), (provided.Repo, provided.Path, provided.Line, provided.Blob, provided.Source));
        Assert.Equal(40, consumed.Commit.Length);
    }

    [Fact]
    public async Task A_consume_no_repository_provides_is_kept_and_shown_and_a_name_that_only_looks_like_a_surface_makes_no_edge()
    {
        var (space, map) = await WebStack();
        using var _ = space;

        var unmatched = await map.UnmatchedAsync(Id("web"), Bound);

        Assert.Equal(["package npm/@shop/clients@5", "package npm/left-pad@6"], unmatched.Select(h => $"{h.Surface.Kind} {h.Surface.Key}@{h.Evidence.Line}"));
        Assert.DoesNotContain(await map.UsesAsync(Id("web"), Bound), e => e.Key.Surface.Key.Contains("clients"));
        Assert.Equal(["image/postgres"], (await map.UnmatchedAsync(Id("infra"), Bound)).Select(h => h.Surface.Key));
        Assert.Equal(["web@6"], (await map.ConsumersAsync(new Surface("package", "npm/left-pad"), Bound)).Select(h => $"{h.Evidence.Repo.Value}@{h.Evidence.Line}"));   // who consumes a surface, matched or not
        Assert.Equal(["web@4"], (await map.ConsumersAsync(new Surface("package", "npm/@shop/client"), Bound)).Select(h => $"{h.Evidence.Repo.Value}@{h.Evidence.Line}"));
    }

    [Fact]
    public async Task Each_edge_stands_on_the_rung_its_evidence_earns_two_exact_file_halves_resolved_a_declared_half_declared_a_looser_name_inferred()
    {
        var (space, map) = await WebStack();
        using var _ = space;

        var rungs = (await map.UsedByAsync(Id("api"), Bound)).ToDictionary(e => $"{e.Key.Consumer.Value}:{e.Key.Surface.Kind}", e => e.Rung);

        Assert.Equal(new Dictionary<string, Rung> { ["web:package"] = Rung.Resolved, ["web:api"] = Rung.Declared, ["infra:infra"] = Rung.Inferred }, rungs);
    }

    [Fact]
    public async Task Coverage_says_which_readers_ran_at_which_commit_the_files_that_could_not_be_read_and_the_file_types_none_understood_and_a_repository_not_read_has_none()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Add("broken", ("package.json", "{ not json"), ("notes.md", "x"), ("logo.png", "x"), ("more.md", "y"));
        var api = space.Commit("api", "again", ("src/util.go", "package main\n"));
        await map.RefreshAllAsync(Bound);

        var covered = map.Coverage(Id("api"))!;
        var broken = map.Coverage(Id("broken"))!;

        Assert.Equal(api, covered.Commit);
        Assert.Equal(space.Clock.Now, covered.At);
        Assert.Equal(["declared 1", "npm 1", "openapi 1"], Say(covered.Readers));
        Assert.Equal([".go 2"], Say(covered.Unread));
        Assert.Empty(covered.Unreadable);
        Assert.Equal(("package.json", true), (broken.Unreadable.Single().Path, broken.Unreadable.Single().Why.Length > 0));
        Assert.Equal([".md 2", ".png 1"], Say(broken.Unread));
        Assert.Empty(broken.Readers);
        Assert.Null(map.Coverage(Id("never-read")));
    }

    [Fact]
    public async Task A_changed_blob_makes_its_halves_stale_until_the_next_refresh_which_reads_only_the_changed_file()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Commit("api", "rename", ("package.json", "{\n  \"name\": \"@shop/sdk\"\n}\n"), ("src/main.go", "package main\n// moved\n"));

        var behind = Assert.Single(await map.BetweenAsync(Id("web"), Id("api"), Bound), e => e.Key.Surface.Kind == "package");
        var untouched = Assert.Single(await map.BetweenAsync(Id("web"), Id("api"), Bound), e => e.Key.Surface.Kind == "api");
        var read = await map.RefreshAsync(Id("api"), Bound);

        Assert.True(Assert.Single(behind.Provided).Stale);
        Assert.False(Assert.Single(behind.Consumed).Stale);
        Assert.All(untouched.Provided, p => Assert.False(p.Stale));   // its file's blob is the one it was read at, though the line moved
        Assert.Equal(1, read);
        Assert.DoesNotContain(await map.UsesAsync(Id("web"), Bound), e => e.Key.Surface.Kind == "package");
        Assert.Contains(await map.UnmatchedAsync(Id("web"), Bound), h => h.Surface.Key == "npm/@shop/client");
        Assert.Equal(0, await map.RefreshAsync(Id("api"), Bound));
    }

    [Fact]
    public async Task An_edge_the_owner_adds_stays_with_its_reason_and_who_added_it_after_the_snapshot_is_deleted_and_rebuilt()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        var routes = Key("web", "infra", "config", "gateway-routes");

        map.Correct(Act.Add, routes, "the web app reads the gateway's route table at start", "root");
        Directory.Delete(space.Sub("map/snapshots"), true);
        var rebuilt = space.Open();
        await rebuilt.RefreshAllAsync(Bound);

        var added = Assert.Single(await rebuilt.UsesAsync(Id("web"), Bound), e => e.Key == routes);
        Assert.Equal((EdgeStatus.Added, Rung.Pinned, "the web app reads the gateway's route table at start"), (added.Status, added.Rung, added.Reason));
        Assert.Empty(added.Consumed);
        var fact = Assert.Single(rebuilt.History(routes));
        Assert.Equal((Act.Add, "root"), (fact.Act, fact.By));
    }

    [Fact]
    public async Task An_edge_the_owner_suppresses_is_still_shown_as_found_and_stays_so_across_a_rebuild_until_restored()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        var package = Key("web", "api", "package", "npm/@shop/client");

        map.Correct(Act.Suppress, package, "the client is bundled, never called", "root");
        var rebuilt = space.Open();
        await rebuilt.RefreshAllAsync(Bound);
        var suppressed = Assert.Single(await rebuilt.UsesAsync(Id("web"), Bound), e => e.Key == package);
        rebuilt.Correct(Act.Restore, package, "it is called after all", "root");
        var restored = Assert.Single(await rebuilt.UsesAsync(Id("web"), Bound), e => e.Key == package);

        Assert.Equal((EdgeStatus.Suppressed, Rung.Resolved), (suppressed.Status, suppressed.Rung));
        Assert.NotEmpty(suppressed.Provided);   // still found: its evidence is there to read
        Assert.Equal((EdgeStatus.Found, "it is called after all"), (restored.Status, rebuilt.History(package).Last().Reason));
        Assert.Equal([Act.Suppress, Act.Restore], rebuilt.History(package).Select(f => f.Act));
    }

    [Fact]
    public async Task An_edge_the_owner_pins_holds_the_pinned_rung_and_says_so_when_its_evidence_vanishes_never_dropping_silently()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        var image = Key("infra", "api", "infra", "image/shop-api");

        map.Correct(Act.Pin, image, "the stack runs this image", "root");
        var pinned = Assert.Single(await map.UsesAsync(Id("infra"), Bound));
        space.Commit("api", "no declared image", ("daoris.json", "{}\n"));
        var rebuilt = space.Open();
        await rebuilt.RefreshAllAsync(Bound);
        var gone = Assert.Single(await rebuilt.UsesAsync(Id("infra"), Bound));

        Assert.Equal((EdgeStatus.Pinned, Rung.Pinned), (pinned.Status, pinned.Rung));
        Assert.Equal((EdgeStatus.PinnedNoEvidence, Rung.Pinned, image), (gone.Status, gone.Rung, gone.Key));
        Assert.Empty(gone.Provided);
        Assert.Contains("image/postgres", (await rebuilt.UnmatchedAsync(Id("infra"), Bound)).Select(h => h.Surface.Key));
    }

    [Fact]
    public async Task A_game_declares_surfaces_no_reader_can_see_and_the_workspace_names_their_kinds_and_a_cycle_is_two_edges()
    {
        using var space = new Workspace();
        Cases.Game(space);
        var map = space.Open(Cases.GameKinds);
        await map.RefreshAllAsync(Bound);

        var gameUses = (await map.UsesAsync(Id("game"), Bound)).Select(e => $"{e.Key.Provider.Value} {e.Key.Surface.Kind} {e.Key.Surface.Key} {e.Rung}").Order();
        var engineUses = (await map.UsesAsync(Id("engine"), Bound)).Select(e => $"{e.Key.Provider.Value} {e.Key.Surface.Kind} {e.Key.Surface.Key} {e.Rung}");
        var unmatched = await map.UnmatchedAsync(Id("game"), Bound);
        var unlisted = space.Open();
        await unlisted.RefreshAllAsync(Bound);

        Assert.Equal(["engine asset shader-bundle Declared", "engine package nuget/Engine Resolved"], gameUses);
        Assert.Equal(["game save player-save Declared"], engineUses);
        Assert.Equal(["nuget/Some.Library"], unmatched.Select(h => h.Surface.Key));   // the game's other project is its own, no dependency between repositories
        Assert.Contains("asset", Assert.Single(unlisted.Coverage(Id("engine"))!.Unreadable).Why);   // without the workspace's kinds the declaration is unreadable, said so
    }

    [Fact]
    public async Task The_report_tells_uses_users_unmatched_consumes_and_coverage_and_marks_a_stale_half_and_a_repository_never_read()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Add("fresh", ("package.json", "{\"name\":\"fresh\"}"));
        space.Commit("api", "rename", ("package.json", "{\n  \"name\": \"@shop/sdk\"\n}\n"));

        var web = await map.ReportAsync(Id("web"), Bound);
        var fresh = await map.ReportAsync(Id("fresh"), Bound);

        Assert.Contains("web uses api: api Shop API (declared)", web);
        Assert.Contains("package npm/@shop/client (resolved, stale: package.json changed since it was read)", web);
        Assert.Contains("consumed at package.json:4", web);
        Assert.Contains("unmatched: package npm/left-pad (package.json:6)", web);
        Assert.Contains("declared 1, npm 1; not understood: none", web);
        Assert.Contains("fresh is not analysed yet", fresh);
    }
}
