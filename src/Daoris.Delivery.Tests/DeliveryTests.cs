using System.Reflection;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

public class DeliveryTests
{
    static CancellationToken Bound => Rig.Bound;

    [Fact]
    public async Task A_candidate_with_no_requirement_lands_is_proved_and_returns_its_copy()
    {
        using var rig = new Rig(max: 1);
        var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
        Assert.Equal(Step.Build, rig.Delivery.Judge(run).Step);
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal(Step.Done, rig.Delivery.Judge(run).Step);
        Assert.Equal(Landing.Landed, (await rig.Slots.IsOnAsync(Rig.Id, commit, "main", Bound)).Answer);
        Assert.True(File.Exists(Path.Combine(rig.Repo.Folder, "b.txt")));
        var facts = await rig.Facts(run, 4);
        Assert.Equal([typeof(Taken), typeof(Submitted), typeof(Landed), typeof(Returned)], facts.Select(f => f.GetType()));
        Assert.Equal(commit, ((Landed)facts[2]).Witness);
        Assert.Equal(commit, ((Submitted)facts[1]).Candidate.Commit);
        var row = Assert.Single(await rig.Rows(1));
        Assert.Equal((RowState.Done, "work", false), (row.State, row.Subject, rig.Delivery.Gone(run.Value)));   // the run names its quest by Subject; its own words head the card
        await rig.Delivery.StartAsync(new SessionId("next"), Rig.Id, Bound);   // the only copy this repository may hold was freed
        rig.Clock.Now += TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1);
        Assert.Equal((false, true), ((await rig.Rows(1)).Any(r => r.Id == run.Value), rig.Delivery.Gone(run.Value)));   // a day after it finished its row is gone, and a question about it with it
    }

    [Fact]
    public async Task A_start_heard_again_for_its_quest_is_the_run_there_is_so_a_host_killed_mid_start_leaves_no_orphan()
    {
        using var rig = new Rig(max: 1);
        var run = new SessionId("q1"); await rig.Delivery.StartAsync(run, Rig.Id, Bound);
        using var quick = new CancellationTokenSource(TimeSpan.FromSeconds(10));   // a second run would wait for the one copy

        await rig.Delivery.StartAsync(run, Rig.Id, quick.Token);
        Assert.IsType<Taken>(Assert.Single(await rig.Facts(run, 1)));
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_landing_ends_with_one_landing_and_one_witness()
    {
        using var rig = new Rig();
        var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
        rig.Repo.Commit("c.txt", "later\n", "line moves on");
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        var merged = await rig.Slots.MergeToLineAsync(Rig.Id, commit, "main", Bound);   // what the process that died had done

        var again = rig.Open();
        await again.LookAsync(Bound);
        await again.LookAsync(Bound);
        Assert.Equal(Step.Done, again.Judge(run).Step);
        Assert.Equal("4", rig.Repo.Git("rev-list", "--count", "main").Trim());   // base, the move, the work, one merge
        var facts = await rig.Facts(run, 4);
        Assert.Equal([typeof(Taken), typeof(Submitted), typeof(Landed), typeof(Returned)], facts.Select(f => f.GetType()));
        Assert.Equal(merged, ((Landed)facts[2]).Witness);
    }

    [Fact]
    public async Task Two_runs_on_one_line_land_one_at_a_time_and_each_waiting_row_shows_its_place()
    {
        using var rig = new Rig();
        var one = await rig.Build("one", "one.txt", "1\n");
        var two = await rig.Build("two", "two.txt", "2\n");
        await rig.Delivery.SubmitAsync(one.Run, one.Commit, Bound);
        await rig.Delivery.SubmitAsync(two.Run, two.Commit, Bound);
        var leases = rig.Leases;
        var before = rig.Repo.Git("rev-parse", "main").Trim();

        var other = await leases.TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);   // the line is being landed on
        var looking = rig.Delivery.LookAsync(Bound);
        while (leases.Of("land.r.main").Count < 3) await Task.Delay(50, Bound);
        var waiting = (await rig.Rows(2)).Select(r => (r.State, r.WaitsOn!.Words!.Key, r.WaitsOn.Words.Args!["place"])).Order().ToList();
        Assert.Equal([(RowState.Waiting, "delivery.waits.lease", "1"), (RowState.Waiting, "delivery.waits.lease", "2")], waiting);
        Assert.Equal(before, rig.Repo.Git("rev-parse", "main").Trim());

        await other.DisposeAsync();
        await looking;
        Assert.All(new[] { one.Run, two.Run }, r => Assert.Equal(Step.Done, rig.Delivery.Judge(r).Step));
        Assert.True(File.Exists(Path.Combine(rig.Repo.Folder, "one.txt")) && File.Exists(Path.Combine(rig.Repo.Folder, "two.txt")));
    }

    [Fact]
    public async Task A_stopped_run_frees_its_copy_and_one_with_no_candidate_offers_the_owner_no_stop()
    {
        using var rig = new Rig(max: 1);
        var run = new SessionId("first"); await rig.Delivery.StartAsync(run, Rig.Id, Bound);
        await rig.Delivery.StopAsync(run, "no longer wanted", Bound);
        var second = new SessionId("second"); await rig.Delivery.StartAsync(second, Rig.Id, Bound);   // the copy was freed

        Assert.Equal((Step.Stopped, Step.Build), (rig.Delivery.Judge(run).Step, rig.Delivery.Judge(second).Step));
        Assert.NotNull((await rig.Delivery.Rows.PressAsync(new Press(second.Value, "stop", null), Bound)).Refusal);   // nothing to send back: only its line's stop ends a run
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_run_sent_back_by_a_press_tells_its_builder_who_pressed_and_never_the_owner_for_another_actor(bool owner)
    {
        using var rig = new Rig();
        var (run, commit) = await rig.Build("work", "y.txt", "y\n");
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        var by = owner ? rig.Actors.Owner : rig.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));
        rig.Permits.Closers.Add(by.Id);

        Assert.Null((await rig.Delivery.Rows.PressAsync(new Press(run.Value, "stop", null, null, by), Bound)).Refusal);

        var findings = Assert.Single(rig.All(run).OfType<Red>()).Findings;
        Assert.Equal((owner, !owner), (findings.StartsWith("The owner stopped"), findings.StartsWith("assistant stopped")));
    }

    [Fact]
    public async Task A_run_stop_sends_the_candidate_back_with_nothing_landed_so_it_needs_close_and_an_actor_without_it_is_refused()
    {
        using var rig = new Rig();
        var (run, commit) = await rig.Build("work", "y.txt", "y\n");
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        var by = rig.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));

        var refusal = (await rig.Delivery.Rows.PressAsync(new Press(run.Value, "stop", null, null, by), Bound)).Refusal!;

        Assert.Equal(("delivery.refused.permission", "close"), (refusal.Key, refusal.Args!["act"]));
        Assert.Empty(rig.All(run).OfType<Red>());
    }

    [Fact]
    public async Task A_push_follows_the_proof_and_one_that_fails_is_a_wait_on_the_push_not_a_landing()
    {
        var remote = new Scratch();
        try
        {
            Repo.GitIn(remote.Path, "init", "-q", "--bare", "-b", "main");
            using var rig = new Rig("""{ "delivery": { "push": true } }""");
            rig.Repo.Git("remote", "add", "origin", remote.Path);
            var clash = await rig.Build("clash", "a.txt", "theirs\n");
            rig.Repo.Commit("a.txt", "ours\n", "line edit");
            await rig.Delivery.SubmitAsync(clash.Run, clash.Commit, Bound);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal("", Repo.GitIn(remote.Path, "branch", "--list").Trim());   // no proof, no push

            var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
            rig.Repo.Git("remote", "set-url", "origin", rig.Scratch.Sub("nowhere.git"));
            await rig.Delivery.SubmitAsync(run, commit, Bound);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal((Step.Land, "push"), (rig.Delivery.Judge(run).Step, rig.Delivery.Judge(run).On));
            Assert.Contains("delivery.waits.push", (await rig.Rows(2)).Select(r => r.WaitsOn?.Words?.Key));

            rig.Repo.Git("remote", "set-url", "origin", remote.Path);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal(Step.Done, rig.Delivery.Judge(run).Step);
            Assert.Equal(rig.Repo.Git("rev-parse", "main").Trim(), Repo.GitIn(remote.Path, "rev-parse", "main").Trim());
        }
        finally { remote.Dispose(); }
    }

    [Fact]
    public void A_run_row_is_headed_by_its_attempt_and_commit_names_its_quest_by_Subject_and_stays_where_it_began()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Taken("r", "quest", "work", "main", "c1", "p");
        var first = new Candidate("abcdef0123", "tree", "change");
        var run = RunState.Of([(t, taken), (t.AddMinutes(1), new Submitted(first)), (t.AddMinutes(5), new Submitted(first with { Commit = "fedcba9876" }))], _ => null);

        var row = DeliveryRows.Describe("run-1", run, Judgement.Of(run, [new("checks")]), 0, []);

        Assert.Equal(("quest", "delivery.run.title", "2", "fedcba9"), (row.Subject, row.Title.Words!.Key, row.Title.Words.Args!["attempt"], row.Detail!.Words!.Args!["commit"]));
        Assert.Equal(t.AddMinutes(1), row.Since);   // when its first candidate came: a step moves what it waits on, never where the run stands in the story
        Assert.Equal(t.AddMinutes(5), row.Evidence.AsOf);
    }

    [Fact]
    public void The_judge_reads_the_facts_by_table()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Taken("r", "quest", "work", "main", "c1", "p");
        var candidate = new Candidate("abc", "tree", "change");
        (DateTimeOffset, RunFact) At(int minutes, RunFact fact) => (t.AddMinutes(minutes), fact);
        var requests = new Requests();
        Waiting Judge(Need[] requirements, params (DateTimeOffset, RunFact)[] facts) => Judgement.Of(RunState.Of(facts, requests.Of), requirements);

        Assert.Equal(new Waiting(Step.Build, "builder", t, null, "submit"), Judge([], At(0, taken)));
        Assert.Equal((Step.Land, "code", t.AddMinutes(1)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)))));
        Assert.Equal((Step.Prove, "requirement:checks", t.AddMinutes(1)), Tuple(Judge([new("checks"), new("reader", true)], At(0, taken), At(1, new Submitted(candidate)))));
        var said = requests.End(requests.Ask("supervisor", "abc", "review"), Outcome.Pass, t.AddMinutes(2));
        Assert.True(RunState.Of([At(0, taken), At(1, new Submitted(candidate)), At(2, said), At(3, new Submitted(candidate with { Commit = "def", Tree = "tree2" }))], requests.Of).Passes(new Need("supervisor", Review: true)));   // a review of any name is of the change: a merge that moves the tree keeps its yes
        Assert.Equal("delivery.requirement.review", DeliveryWords.Requirement(new Need("supervisor", Review: true)).Key);   // a role's review is worded as a review, never as a gate
        var pass = requests.End(requests.Ask("checks", "abc", key: "tree"), Outcome.Pass, t.AddMinutes(2));
        Assert.Equal((Step.Prove, "requirement:reader", t.AddMinutes(2)), Tuple(Judge([new("checks"), new("reader", true)], At(0, taken), At(1, new Submitted(candidate)), At(2, pass))));
        var ask = requests.Ask("checks", "abc", key: "tree", deadline: t.AddMinutes(16));
        Assert.Equal(new Waiting(Step.Prove, "requirement:checks", t.AddMinutes(2), t.AddMinutes(16), "answer"), Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate)), At(2, ask)));
        Assert.Equal(new Waiting(Step.Build, "builder", t.AddMinutes(3), null, "fix"),   // a red goes back to the builder
            Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate)), At(2, ask), At(3, new Red("checks", "why", "abc"))));
        Waiting Retry(int streak) => Judge([new("checks")], [At(0, taken), At(1, new Submitted(candidate)), .. Enumerable.Range(0, streak).Select(i => At(2 + 2 * i, requests.End(requests.Ask("checks", "abc", key: "tree"), Outcome.Broken, t.AddMinutes(3 + 2 * i))))]);
        Assert.Equal([1, 4, 16], new[] { 1, 2, 3 }.Select(s => (Retry(s).Deadline!.Value - Retry(s).Since).TotalMinutes));   // asked again after these minutes
        Assert.Null(Retry(4).Deadline);   // and then it counts as refused
        Assert.Equal(Step.Prove, Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate with { Commit = "def" })), At(2, new Red("checks", "late", "abc"))).Step);   // a red for an earlier candidate is ignored
        var blocked = new Blocked(Step.Land, "conflict", "clash", ["a.txt"]);
        Assert.Equal((Step.Land, "conflict", t.AddMinutes(2)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(2, blocked))));
        Assert.Equal((Step.Return, "code", t.AddMinutes(3)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(2, blocked), At(3, new Landed("w")))));
        Assert.Equal((Step.Done, "", t.AddMinutes(4)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(3, new Landed("w")), At(4, new Returned()))));
        Assert.Equal((Step.Stopped, "code", t.AddMinutes(2)), Tuple(Judge([], At(0, taken), At(2, new Stopped("why")))));

        static (Step, string, DateTimeOffset) Tuple(Waiting w) => (w.Step, w.On, w.Since);
    }

    [Fact]
    public void A_declaration_is_read_with_defaults_where_it_is_absent()
    {
        var none = Declaration.Parse(null);
        Assert.Equal(("main", false, 0, 0), (none.Line, none.Push, none.Checks.Count, none.Requirements.Count));
        var full = Declaration.Parse("""
            { "checks": [ { "name": "checks", "run": "node tools/rebuild-checks.ts", "heavy": true, "minutes": 15 }, { "name": "reader", "role": "reader", "minutes": 20 } ],
              "delivery": { "line": "release", "push": true } }
            """);
        Assert.Equal(("release", true), (full.Line, full.Push));
        Assert.Equal([new Check("checks", "node tools/rebuild-checks.ts", null, true, 15), new Check("reader", null, "reader", false, 20)], full.Checks);
        Assert.Equal([new Need("checks"), new Need("reader", Review: true)], full.Requirements);
    }

    [Theory]
    [InlineData("""{ "gates": [ { "name": "checks", "run": "node t.ts" } ] }""", "daoris apply")]
    [InlineData("""{ "delivery": { "readers": { "families": ["openai"] } } }""", "daoris apply")]
    [InlineData("""{ "checks": [ { "name": "x", "run": "node t.ts", "role": "reader" } ] }""", "exactly one of run and role")]
    [InlineData("""{ "checks": [ { "name": "x" } ] }""", "exactly one of run and role")]
    [InlineData("""{ "checks": [ { "name": "x", "run": "a" }, { "name": "x", "role": "reader" } ] }""", "declared twice")]
    [InlineData("""{ "checks": [ null ] }""", "a check is empty")]
    public void A_declaration_in_the_old_form_or_with_a_check_that_is_neither_a_command_nor_a_role_is_refused_in_one_sentence(string json, string said)
    {
        var refused = Assert.Throws<DeclarationRefused>(() => Declaration.Parse(json));
        Assert.Contains(said, refused.Message);
    }

    [Fact]
    public async Task A_run_in_a_repository_whose_declaration_is_in_the_old_form_is_blocked_and_lands_nothing()
    {
        using var rig = new Rig("""{ "gates": [ { "name": "checks", "run": "node gate.mjs" } ] }""");
        var refused = await Assert.ThrowsAsync<DeclarationRefused>(() => rig.Delivery.StartAsync(new SessionId("old"), Rig.Id, Rig.Bound));
        Assert.Contains("daoris apply", refused.Message);
        Assert.Empty(rig.Repo.Git("branch", "--list", "old"));
    }

    [Fact]
    public void Every_word_the_unit_names_is_in_the_catalogue_in_both_languages_and_no_other()
    {
        var assembly = typeof(Delivery).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        var named = typeof(DeliveryWords).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(named, catalogue.Keys.Order());
        foreach (var (key, texts) in catalogue)
        {
            Assert.Equal(["en", "zh"], texts.Keys.Order());
            Assert.Contains(texts["zh"], c => c >= 0x4e00 && c <= 0x9fff);
            Assert.False(string.IsNullOrWhiteSpace(texts["en"]), key);
        }
    }
}
