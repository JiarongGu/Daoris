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
        Assert.Equal(["image/registry.example.test/shop/shop-api@3", "image/postgres@7"], (await map.UnmatchedAsync(Id("infra"), Bound)).Select(h => $"{h.Surface.Key}@{h.Evidence.Line}"));   // an image under a registry's name is another name
        Assert.Equal(["web@6"], (await map.ConsumersAsync(new Surface("package", "npm/left-pad"), Bound)).Select(h => $"{h.Evidence.Repo.Value}@{h.Evidence.Line}"));   // who consumes a surface, matched or not
        Assert.Equal(["web@4"], (await map.ConsumersAsync(new Surface("package", "npm/@shop/client"), Bound)).Select(h => $"{h.Evidence.Repo.Value}@{h.Evidence.Line}"));
    }

    [Fact]
    public async Task Each_edge_stands_on_the_rung_its_evidence_earns_two_exact_file_halves_resolved_and_a_declared_half_declared()
    {
        var (space, map) = await WebStack();
        using var _ = space;

        var rungs = (await map.UsedByAsync(Id("api"), Bound)).ToDictionary(e => $"{e.Key.Consumer.Value}:{e.Key.Surface.Kind}", e => e.Rung);

        Assert.Equal(new Dictionary<string, Rung> { ["web:package"] = Rung.Resolved, ["web:api"] = Rung.Declared, ["infra:infra"] = Rung.Declared }, rungs);
    }

    [Fact]
    public async Task A_key_several_repositories_provide_is_shown_as_ambiguous_with_its_candidates_and_makes_no_edge_to_any()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Add("api-old", ("openapi.yaml", "openapi: 3.0.3\ninfo:\n  title: Shop API\n"));
        await map.RefreshAllAsync(Bound);

        var ambiguous = Assert.Single(await map.AmbiguousAsync(Id("web"), Bound));

        Assert.Equal("api Shop API", $"{ambiguous.Consume.Surface.Kind} {ambiguous.Consume.Surface.Key}");
        Assert.Equal(["api", "api-old"], ambiguous.Candidates.Select(c => c.Value).Order());
        Assert.DoesNotContain(await map.UsesAsync(Id("web"), Bound), e => e.Key.Surface.Kind == "api");
        Assert.Contains("ambiguous: api Shop API (daoris.json:3) is provided by api, api-old", await map.ReportAsync(Id("web"), Bound));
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
        Assert.Equal(["npm 0"], Say(broken.Readers));   // a reader that ran and failed is still accounted for
        Assert.Null(map.Coverage(Id("never-read")));
    }

    [Fact]
    public async Task Files_under_excluded_paths_are_skipped_and_counted_by_default_and_by_what_the_repository_declares()
    {
        using var space = new Workspace();
        space.Add("r", ("package.json", "{\"name\":\"top\"}"), ("node_modules/x/package.json", "{\"name\":\"x\"}"), ("examples/a/package.json", "{\"name\":\"a\"}"), ("test/fixtures/p/package.json", "{\"name\":\"p\"}"),
            ("docs/sample/package.json", "{\"name\":\"s\"}"), ("daoris.json", "{\"map\":{\"exclude\":[\"docs/sample\"]}}"));
        var map = space.Open();

        await map.RefreshAllAsync(Bound);
        var covered = map.Coverage(Id("r"))!;

        Assert.Equal(["declared 1", "npm 1"], Say(covered.Readers));
        Assert.Equal(4, covered.Excluded);
        Assert.Empty(covered.Unread);
    }

    [Fact]
    public async Task An_invalid_kind_list_reports_its_reason_and_keeps_the_declarations_exclusions()
    {
        using var space = new Workspace();
        space.Add("game", ("daoris.json", """{"map":{"kinds":42,"exclude":["samples"]}}"""), ("samples/package.json", "{}"));
        var map = space.Open();
        await map.RefreshAllAsync(Bound);

        var coverage = map.Coverage(Id("game"))!;
        Assert.Contains("map.kinds", Assert.Single(coverage.Unreadable).Why);
        Assert.Equal(1, coverage.Excluded);
    }

    [Fact]
    public async Task A_changed_blob_marks_its_halves_stale_when_the_line_is_checked_until_a_refresh_reads_only_the_changed_file()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Commit("api", "rename", ("package.json", "{\n  \"name\": \"@shop/sdk\"\n}\n"), ("src/main.go", "package main\n// moved\n"));

        Assert.True(await map.CheckAsync(Id("api"), Bound));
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
    public async Task A_manifest_added_at_a_moved_tip_gives_its_halves_after_the_refresh_and_one_removed_drops_them()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Commit("api", "tools", ("tools/package.json", "{\n  \"name\": \"shop-tools\"\n}\n"));
        space.Commit("web", "use tools", ("package.json", "{\n  \"name\": \"shop-web\",\n  \"dependencies\": {\n    \"shop-tools\": \"1\"\n  }\n}\n"));

        await map.RefreshAllAsync(Bound);
        var added = await map.UsedByAsync(Id("api"), Bound);
        space.Commit("api", "no tools", ("tools/package.json", null));
        await map.RefreshAllAsync(Bound);

        Assert.Contains(added, e => e.Key.Surface.Key == "npm/shop-tools" && e.Key.Consumer == Id("web"));
        Assert.DoesNotContain(await map.UsedByAsync(Id("api"), Bound), e => e.Key.Surface.Key == "npm/shop-tools");
        Assert.Equal(["declared 1", "npm 1", "openapi 1"], Say(map.Coverage(Id("api"))!.Readers));
    }

    [Fact]
    public async Task A_query_asks_git_for_nothing_and_says_when_the_line_moved_since_it_was_read()
    {
        using var space = new Workspace();
        Cases.WebStack(space);
        var counted = new CountingSnapshots(space.Copies);
        var map = space.Open(snapshots: counted);
        await map.RefreshAllAsync(Bound);
        space.Commit("web", "moved", ("README.md", "x"));
        await map.CheckAsync(Id("web"), Bound);
        var before = counted.All;

        await map.UsesAsync(Id("web"), Bound);
        await map.UsedByAsync(Id("api"), Bound);
        await map.UnmatchedAsync(Id("web"), Bound);
        var report = await map.ReportAsync(Id("web"), Bound);

        Assert.Equal(before, counted.All);
        Assert.Contains("the line moved since it was read; a refresh is due", report);
    }

    [Fact]
    public async Task Many_triggers_in_a_burst_make_one_refresh_and_at_most_one_more_behind_it()
    {
        using var space = new Workspace();
        Cases.WebStack(space);
        var counted = new CountingSnapshots(space.Copies);
        var map = space.Open(snapshots: counted);

        var flights = Enumerable.Range(0, 30).Select(i => map.Request(said => { }, Bound)).ToList();
        await Task.WhenAll(flights);

        Assert.InRange(counted.Tips, 3, 6);   // three repositories, one pass or two
        Assert.NotNull(map.Coverage(Id("web")));
    }

    [Fact]
    public async Task A_new_reader_version_reads_that_readers_files_again_though_their_blobs_match_and_retries_the_unreadable()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Add("broken", ("package.json", "{ not json"));
        await map.RefreshAllAsync(Bound);
        var next = new Dictionary<string, int>(Readers.Versions) { ["npm"] = Readers.Versions["npm"] + 1 };
        var again = space.Open(versions: next);

        var api = await again.RefreshAsync(Id("api"), Bound);
        var broken = await again.RefreshAsync(Id("broken"), Bound);
        var web = await again.RefreshAsync(Id("web"), Bound);

        Assert.Equal((1, 1, 1), (api, broken, web));   // api: its package.json, not its spec or declaration; web: the manifest only
        Assert.Equal(0, await again.RefreshAsync(Id("api"), Bound));
        Assert.Equal("package.json", Assert.Single(again.Coverage(Id("broken"))!.Unreadable).Path);
    }

    [Fact]
    public async Task A_repository_that_cannot_be_read_never_stops_the_rest_and_says_why_without_a_machine_path()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Register("ghost");
        space.Add("trunk", ("package.json", "{\"name\":\"t\"}"));
        space.Rename("trunk", "trunk-line");
        space.Commit("web", "moved", ("package.json", "{\"name\":\"shop-web\"}"));

        var failed = await map.RefreshAllAsync(Bound);

        Assert.Equal(["ghost", "trunk"], failed.Select(f => f.Split(':')[0]));
        Assert.DoesNotContain(space.Root, string.Join(' ', failed));
        Assert.All(new[] { "ghost", "trunk" }, name => Assert.False(string.IsNullOrWhiteSpace(map.Coverage(Id(name))!.Failure)));
        Assert.Contains("not read: ", await map.ReportAsync(Id("ghost"), Bound));
        Assert.Null(map.Coverage(Id("web"))!.Failure);   // the rest was read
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
    public async Task Of_the_owners_acts_on_an_edge_the_latest_wins_and_its_key_is_read_ignoring_case_as_the_matcher_reads_it()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        var shouted = Key("web", "api", "package", "NPM/@SHOP/CLIENT");
        var routes = Key("web", "infra", "config", "gateway-routes");

        map.Correct(Act.Suppress, shouted, "not called", "root");
        var suppressed = Assert.Single(await map.UsesAsync(Id("web"), Bound), e => e.Key.Surface.Kind == "package");
        map.Correct(Act.Add, shouted, "called after all", "root");
        var added = Assert.Single(await map.UsesAsync(Id("web"), Bound), e => e.Key.Surface.Kind == "package");
        map.Correct(Act.Add, routes, "reads the routes", "root");
        map.Correct(Act.Suppress, routes, "no longer", "root");

        Assert.Equal(EdgeStatus.Suppressed, suppressed.Status);
        Assert.Equal((EdgeStatus.Found, "called after all"), (added.Status, added.Reason));
        Assert.DoesNotContain(await map.UsesAsync(Id("web"), Bound), e => e.Key == routes);   // suppressed and never found: nothing to show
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
        Assert.Contains("image/shop-api", (await rebuilt.UnmatchedAsync(Id("infra"), Bound)).Select(h => h.Surface.Key));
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
    public async Task Refreshing_a_kind_declaration_rechecks_other_repositories_unchanged_surfaces()
    {
        using var space = new Workspace();
        space.Add("game", ("daoris.json", """{"consumes":[{"kind":"asset","key":"terrain"}]}"""));
        space.Add("library", ("daoris.json", """{"provides":[{"kind":"asset","key":"terrain"}]}"""));
        var map = space.Open();
        await map.RefreshAllAsync(Bound);
        Assert.Empty(await map.UsesAsync(Id("game"), Bound));

        space.Commit("library", "declare asset", ("daoris.json", """{"map":{"kinds":["asset"]},"provides":[{"kind":"asset","key":"terrain"}]}"""));
        await map.RefreshAsync(Id("library"), Bound);
        Assert.Equal(Id("library"), Assert.Single(await map.UsesAsync(Id("game"), Bound)).Key.Provider);

        space.Commit("library", "withdraw asset kind", ("daoris.json", """{"provides":[{"kind":"asset","key":"terrain"}]}"""));
        await space.Open().RefreshAsync(Id("library"), Bound);
        Assert.Empty(await space.Open().UsesAsync(Id("game"), Bound));
        Assert.Contains("asset", Assert.Single(space.Open().Coverage(Id("game"))!.Unreadable).Why);
    }

    [Fact]
    public async Task The_report_tells_uses_users_unmatched_consumes_and_coverage_and_marks_a_stale_half_and_a_repository_never_read()
    {
        var (space, map) = await WebStack();
        using var _ = space;
        space.Add("fresh", ("package.json", "{\"name\":\"fresh\"}"));
        space.Commit("api", "rename", ("package.json", "{\n  \"name\": \"@shop/sdk\"\n}\n"));
        await map.CheckAsync(Id("api"), Bound);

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
