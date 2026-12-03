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
    public void A_second_land_for_the_same_session_is_ignored_and_never_resets_what_the_landing_folded()
    {
        var landing = LandingState.Of([(default, new Land("r", "main")), (default, new Submitted(new Candidate("abcdef0123", "tree", "change"))), (default, new Land("r", "other"))], _ => null);
        Assert.Equal(("main", "abcdef0123"), (landing.Land.Line, landing.Candidate?.Commit));
    }

    [Fact]
    public async Task A_candidate_with_no_requirement_lands_and_the_copy_stays_the_sessions_to_return()
    {
        using var rig = new Rig(max: 2);
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        Assert.Equal(Landing.Landed, (await rig.Slots.IsOnAsync(Rig.Id, commit, "main", Bound)).Answer);
        Assert.True(File.Exists(Path.Combine(rig.Repo.Folder, "b.txt")));
        var facts = await rig.Facts(session, 3);
        Assert.Equal([typeof(Land), typeof(Submitted), typeof(Landed)], facts.Select(f => f.GetType()));   // the first candidate writes what the act is for; nothing is taken or returned here
        Assert.Equal(("r", "main"), (((Land)facts[0]).Repo, ((Land)facts[0]).Line));
        Assert.Equal(commit, ((Landed)facts[2]).Witness);
        Assert.Equal(commit, ((Submitted)facts[1]).Candidate.Commit);
        Assert.Contains("refs/heads/work", rig.Repo.Git("worktree", "list", "--porcelain"));   // Delivery never returns a copy: the branch is still checked out in the session's
        var row = Assert.Single(await rig.Rows(1));
        Assert.Equal((RowState.Done, "work", false), (row.State, row.Subject, rig.Delivery.Gone(session.Value)));   // the landing names its session by Subject; its own words head the card
        var next = await rig.Build("next", "n.txt", "n\n");
        await rig.Delivery.LandAsync(next.Run, Rig.Id, next.Commit, Bound);   // another landing keeps the rows from being empty
        rig.Clock.Now += TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1);
        Assert.Equal((false, true), ((await rig.Rows(1)).Any(r => r.Id == session.Value), rig.Delivery.Gone(session.Value)));   // a day after it finished its row is gone, and a question about it with it
    }

    [Fact]
    public async Task A_commit_landed_again_is_the_one_candidate_there_is_so_a_session_killed_after_its_commit_leaves_one_landing()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);

        Assert.Equal((1, 1), (rig.All(session).OfType<Land>().Count(), rig.All(session).OfType<Submitted>().Count()));
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_landing_ends_with_one_landing_and_one_witness()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        rig.Repo.Commit("c.txt", "later\n", "line moves on");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        var merged = await rig.Slots.MergeToLineAsync(Rig.Id, commit, "main", Bound);   // what the process that died had done

        var again = rig.Open();
        await again.LookAsync(Bound);
        await again.LookAsync(Bound);
        Assert.Equal(Step.Done, again.Judge(session).Step);
        Assert.Equal("4", rig.Repo.Git("rev-list", "--count", "main").Trim());   // base, the move, the work, one merge
        var facts = await rig.Facts(session, 3);
        Assert.Equal([typeof(Land), typeof(Submitted), typeof(Landed)], facts.Select(f => f.GetType()));
        Assert.Equal(merged, ((Landed)facts[2]).Witness);
    }

    [Fact]
    public async Task Two_runs_on_one_line_land_one_at_a_time_and_each_waiting_row_shows_its_place()
    {
        using var rig = new Rig();
        var one = await rig.Build("one", "one.txt", "1\n");
        var two = await rig.Build("two", "two.txt", "2\n");
        await rig.Delivery.LandAsync(one.Run, Rig.Id, one.Commit, Bound);
        await rig.Delivery.LandAsync(two.Run, Rig.Id, two.Commit, Bound);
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
    public async Task A_session_that_never_committed_has_no_landing_log_and_stopping_it_is_a_no_op_that_keeps_its_copy()
    {
        using var rig = new Rig(max: 1);
        var session = new SessionId("first");
        await rig.Take(session);
        await rig.Delivery.StopAsync(session, "no longer wanted", Bound);

        Assert.False(File.Exists(Path.Combine(rig.Scratch.Sub("state"), "landings", session.Value + ".jsonl")));
        Assert.Contains("refs/heads/first", rig.Repo.Git("worktree", "list", "--porcelain"));   // the session's own copy: Delivery returns none
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_landing_sent_back_by_a_press_tells_its_builder_who_pressed_and_never_the_owner_for_another_actor(bool owner)
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "y.txt", "y\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        var by = owner ? rig.Actors.Owner : rig.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));
        rig.Permits.Closers.Add(by.Id);

        Assert.Null((await rig.Delivery.Rows.PressAsync(new Press(session.Value, "stop", null, null, by), Bound)).Refusal);

        var findings = Assert.Single(rig.All(session).OfType<Red>()).Findings;
        Assert.Equal((owner, !owner), (findings.StartsWith("The owner stopped"), findings.StartsWith("assistant stopped")));
    }

    [Fact]
    public async Task A_landing_stop_sends_the_candidate_back_with_nothing_landed_so_it_needs_close_and_an_actor_without_it_is_refused()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "y.txt", "y\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        var by = rig.Actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));

        var refusal = (await rig.Delivery.Rows.PressAsync(new Press(session.Value, "stop", null, null, by), Bound)).Refusal!;

        Assert.Equal(("delivery.refused.permission", "close"), (refusal.Key, refusal.Args!["act"]));
        Assert.Empty(rig.All(session).OfType<Red>());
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
            await rig.Delivery.LandAsync(clash.Run, Rig.Id, clash.Commit, Bound);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal("", Repo.GitIn(remote.Path, "branch", "--list").Trim());   // no proof, no push

            var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
            rig.Repo.Git("remote", "set-url", "origin", rig.Scratch.Sub("nowhere.git"));
            await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal((Step.Land, "push"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
            Assert.Contains("delivery.waits.push", (await rig.Rows(2)).Select(r => r.WaitsOn?.Words?.Key));

            rig.Repo.Git("remote", "set-url", "origin", remote.Path);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
            Assert.Equal(rig.Repo.Git("rev-parse", "main").Trim(), Repo.GitIn(remote.Path, "rev-parse", "main").Trim());
        }
        finally { remote.Dispose(); }
    }

    [Fact]
    public void A_landing_row_is_headed_by_its_attempt_and_commit_names_its_session_by_Subject_and_stays_where_it_began()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Land("r", "main");
        var first = new Candidate("abcdef0123", "tree", "change");
        var landing = LandingState.Of([(t, taken), (t.AddMinutes(1), new Submitted(first)), (t.AddMinutes(5), new Submitted(first with { Commit = "fedcba9876" }))], _ => null);

        var row = DeliveryRows.Describe("landing-1", landing, Judgement.Of(landing, [new("checks")]), 0, []);

        Assert.Equal(("landing-1", "delivery.landing.title", "2", "fedcba9"), (row.Subject, row.Title.Words!.Key, row.Title.Words.Args!["attempt"], row.Detail!.Words!.Args!["commit"]));
        Assert.Equal(t.AddMinutes(1), row.Since);   // when its first candidate came: a step moves what it waits on, never where the landing stands in the story
        Assert.Equal(t.AddMinutes(5), row.Evidence.AsOf);
    }

    [Fact]
    public void The_judge_reads_the_facts_by_table()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Land("r", "main");
        var candidate = new Candidate("abc", "tree", "change");
        (DateTimeOffset, LandingFact) At(int minutes, LandingFact fact) => (t.AddMinutes(minutes), fact);
        var requests = new Requests();
        Waiting Judge(Need[] requirements, params (DateTimeOffset, LandingFact)[] facts) => Judgement.Of(LandingState.Of(facts, requests.Of), requirements);

        Assert.Equal((Step.Prove, "code", t), Tuple(Judge([], At(0, taken))));   // a Land with no candidate yet (a kill between the two facts): the commit comes again
        Assert.Equal((Step.Land, "code", t.AddMinutes(1)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)))));
        Assert.Equal((Step.Prove, "requirement:checks", t.AddMinutes(1)), Tuple(Judge([new("checks"), new("reader", true)], At(0, taken), At(1, new Submitted(candidate)))));
        var said = requests.End(requests.Ask("supervisor", "abc", "review"), Outcome.Pass, t.AddMinutes(2));
        Assert.True(LandingState.Of([At(0, taken), At(1, new Submitted(candidate)), At(2, said), At(3, new Submitted(candidate with { Commit = "def", Tree = "tree2" }))], requests.Of).Passes(new Need("supervisor", Review: true)));   // a review of any name is of the change: a merge that moves the tree keeps its yes
        Assert.Equal("delivery.requirement.review", DeliveryWords.Requirement(new Need("supervisor", Review: true)).Key);   // a role's review is worded as a review, never as a gate
        var pass = requests.End(requests.Ask("checks", "abc", key: "tree"), Outcome.Pass, t.AddMinutes(2));
        Assert.Equal((Step.Prove, "requirement:reader", t.AddMinutes(2)), Tuple(Judge([new("checks"), new("reader", true)], At(0, taken), At(1, new Submitted(candidate)), At(2, pass))));
        var ask = requests.Ask("checks", "abc", key: "tree", deadline: t.AddMinutes(16));
        Assert.Equal(new Waiting(Step.Prove, "requirement:checks", t.AddMinutes(2), t.AddMinutes(16), "answer"), Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate)), At(2, ask)));
        Assert.Equal(new Waiting(Step.Red, "", t.AddMinutes(3), null, null),   // a red ends the act for that candidate; the next commit is judged in the same log
            Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate)), At(2, ask), At(3, new Red("checks", "why", "abc"))));
        Waiting Retry(int streak) => Judge([new("checks")], [At(0, taken), At(1, new Submitted(candidate)), .. Enumerable.Range(0, streak).Select(i => At(2 + 2 * i, requests.End(requests.Ask("checks", "abc", key: "tree"), Outcome.Broken, t.AddMinutes(3 + 2 * i))))]);
        Assert.Equal([1, 4, 16], new[] { 1, 2, 3 }.Select(s => (Retry(s).Deadline!.Value - Retry(s).Since).TotalMinutes));   // asked again after these minutes
        Assert.Null(Retry(4).Deadline);   // and then it counts as refused
        Assert.Equal(Step.Prove, Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate with { Commit = "def" })), At(2, new Red("checks", "late", "abc"))).Step);   // a red for an earlier candidate is ignored
        var blocked = new Blocked(Step.Land, "conflict", "clash", ["a.txt"]);
        Assert.Equal((Step.Land, "conflict", t.AddMinutes(2)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(2, blocked))));
        Assert.Equal((Step.Done, "", t.AddMinutes(3)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(2, blocked), At(3, new Landed("w")))));
        Assert.Equal((Step.Stopped, "", t.AddMinutes(2)), Tuple(Judge([], At(0, taken), At(2, new Stopped("why")))));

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
    public void A_repository_whose_declaration_is_in_the_old_form_names_no_line_in_one_sentence_naming_daoris_apply()
    {
        using var rig = new Rig("""{ "gates": [ { "name": "checks", "run": "node gate.mjs" } ] }""");
        var refused = Assert.Throws<DeclarationRefused>(() => rig.Delivery.LineOf(Rig.Id));
        Assert.Contains("daoris apply", refused.Message);
    }

    [Fact]
    public async Task A_first_commit_in_a_repository_whose_declaration_is_refused_is_refused_with_the_sentence_and_writes_no_landing_while_another_repository_lands()
    {
        using var rig = new Rig();
        var refused = await Assert.ThrowsAsync<DeclarationRefused>(() => rig.Delivery.LandAsync(new SessionId("held"), new RepoId("bad"), "abc", Bound));
        Assert.Contains("daoris apply", refused.Message);
        Assert.False(File.Exists(Path.Combine(rig.Scratch.Sub("state"), "landings", "held.jsonl")));   // nothing is opened for it

        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Fact]
    public async Task A_landing_is_of_the_repository_of_its_first_commit_and_a_commit_named_for_another_is_refused()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);

        await Assert.ThrowsAsync<ArgumentException>(() => rig.Delivery.LandAsync(session, new RepoId("bad"), rig.Commit("work", "c.txt", "more\n"), Bound));
    }

    [Fact]
    public async Task A_log_an_earlier_build_wrote_that_opens_with_taken_is_no_landing_so_a_look_does_not_fault_on_it_sets_no_timer_and_draws_no_row()
    {
        using var rig = new Rig();
        var landings = Path.Combine(rig.Scratch.Sub("state"), "landings");
        Directory.CreateDirectory(landings);
        File.WriteAllText(Path.Combine(landings, "old.jsonl"), """{"seq":1,"at":"2026-01-01T00:00:00+00:00","fact":{"kind":"taken","repo":"r","session":"old","branch":"old","line":"main","copyId":"c","copyPath":"p"}}""" + Environment.NewLine);
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);

        await rig.Delivery.LookAsync(Bound);   // throws where the old log is acted on

        Assert.Empty(rig.Bus.Pending("delivery.wake@1", "old"));
        Assert.DoesNotContain(await rig.Rows(1), r => r.Id.StartsWith("old", StringComparison.Ordinal));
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
