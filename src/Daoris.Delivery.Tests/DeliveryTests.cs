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
        Assert.Equal((RowState.Done, "quest work"), (row.State, row.Title.Authored));
        await rig.Delivery.StartAsync(Rig.Id, "next", "next", Bound);   // the only copy this repository may hold was freed
    }

    [Fact]
    public async Task A_conflict_on_landing_waits_on_the_owner_with_the_paths_and_never_lands()
    {
        using var rig = new Rig();
        var (run, commit) = await rig.Build("work", "a.txt", "theirs\n");
        var edit = rig.Repo.Commit("a.txt", "ours\n", "line edit");
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        await rig.Delivery.LookAsync(Bound);
        var first = rig.Delivery.Judge(run);
        rig.Clock.Now += TimeSpan.FromMinutes(5);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal((Step.Land, "conflict"), (first.Step, first.On));
        Assert.Equal(first, rig.Delivery.Judge(run));   // a look again does not restart the wait
        Assert.Equal(edit, rig.Repo.Git("rev-parse", "main").Trim());
        var row = Assert.Single(await rig.Rows(1));
        Assert.Equal(RowState.NeedsYou, row.State);
        Assert.Equal("a.txt", row.WaitsOn!.Words!.Args!["paths"]);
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
    public async Task A_declared_requirement_keeps_the_run_from_landing()
    {
        using var rig = new Rig("""{ "gates": [ { "name": "checks", "run": "x" } ] }""");
        var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        await rig.Delivery.LookAsync(Bound);
        var waiting = rig.Delivery.Judge(run);
        Assert.Equal((Step.Prove, "requirement:checks"), (waiting.Step, waiting.On));
        Assert.Equal(Landing.NotLanded, (await rig.Slots.IsOnAsync(Rig.Id, commit, "main", Bound)).Answer);
    }

    [Fact]
    public async Task A_declared_push_reaches_the_remote_when_the_run_lands()
    {
        var remote = new Scratch();
        try
        {
            Repo.GitIn(remote.Path, "init", "-q", "--bare", "-b", "main");
            using var rig = new Rig("""{ "delivery": { "push": true } }""");
            rig.Repo.Git("remote", "add", "origin", remote.Path);
            var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
            await rig.Delivery.SubmitAsync(run, commit, Bound);
            await rig.Delivery.LookAsync(Bound);
            Assert.Equal(Step.Done, rig.Delivery.Judge(run).Step);
            Assert.Equal(rig.Repo.Git("rev-parse", "main").Trim(), Repo.GitIn(remote.Path, "rev-parse", "main").Trim());
        }
        finally { remote.Dispose(); }
    }

    [Fact]
    public async Task A_stopped_run_frees_its_copy_and_a_press_of_stop_does_the_same()
    {
        using var rig = new Rig(max: 1);
        var run = await rig.Delivery.StartAsync(Rig.Id, "first", "first", Bound);
        await rig.Delivery.StopAsync(run, "no longer wanted", Bound);
        var second = await rig.Delivery.StartAsync(Rig.Id, "second", "second", Bound);   // the copy was freed
        var answer = await rig.Delivery.Rows.PressAsync(new Press(second.Value, "stop", null), Bound);

        Assert.Equal(Step.Stopped, rig.Delivery.Judge(run).Step);
        Assert.Equal(Step.Stopped, rig.Delivery.Judge(second).Step);
        Assert.Equal(RowState.Failed, answer.Row!.State);
        var refused = await rig.Delivery.Rows.PressAsync(new Press(second.Value, "stop", null), Bound);
        Assert.NotNull(refused.Refusal);   // a finished run offers no stop
    }

    [Fact]
    public async Task A_submit_that_arrives_while_the_run_waits_for_the_lease_is_not_landed_by_that_wait()
    {
        using var rig = new Rig();
        var (run, first) = await rig.Build("work", "one.txt", "1\n");
        await rig.Delivery.SubmitAsync(run, first, Bound);
        var leases = rig.Leases;
        var other = await leases.TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);
        var looking = rig.Delivery.LookAsync(Bound);
        while (leases.Of("land.r.main").Count < 2) await Task.Delay(50, Bound);
        var second = rig.Commit("work", "two.txt", "2\n");
        await rig.Delivery.SubmitAsync(run, second, Bound);
        await other.DisposeAsync();
        await looking;

        Assert.Equal(Step.Land, rig.Delivery.Judge(run).Step);
        Assert.False(File.Exists(Path.Combine(rig.Repo.Folder, "one.txt")));
        await rig.Delivery.LookAsync(Bound);   // the candidate that is there now lands, whole
        Assert.Equal(Step.Done, rig.Delivery.Judge(run).Step);
        Assert.True(File.Exists(Path.Combine(rig.Repo.Folder, "two.txt")));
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
        }
        finally { remote.Dispose(); }
    }

    [Fact]
    public async Task A_wait_keeps_its_time_when_a_look_meets_the_lease_held_by_another()
    {
        using var rig = new Rig();
        var (run, commit) = await rig.Build("work", "a.txt", "theirs\n");
        rig.Repo.Commit("a.txt", "ours\n", "line edit");
        await rig.Delivery.SubmitAsync(run, commit, Bound);
        await rig.Delivery.LookAsync(Bound);
        var first = rig.Delivery.Judge(run);

        rig.Clock.Now += TimeSpan.FromMinutes(5);
        var leases = rig.Leases;
        var other = await leases.TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);
        var looking = rig.Delivery.LookAsync(Bound);
        while (leases.Of("land.r.main").Count < 2) await Task.Delay(50, Bound);
        await other.DisposeAsync();
        await looking;
        Assert.Equal(first, rig.Delivery.Judge(run));
    }

    [Fact]
    public void The_judge_reads_the_facts_by_table()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Taken("r", "quest", "work", "main", "c1", "p");
        var candidate = new Candidate("abc", "tree", "change");
        (DateTimeOffset, RunFact) At(int minutes, RunFact fact) => (t.AddMinutes(minutes), fact);
        Waiting Judge(string[] requirements, params (DateTimeOffset, RunFact)[] facts) => Judgement.Of(RunState.Of(facts), requirements);

        Assert.Equal(new Waiting(Step.Build, "builder", t, null, "submit"), Judge([], At(0, taken)));
        Assert.Equal((Step.Land, "code", t.AddMinutes(1)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)))));
        Assert.Equal((Step.Prove, "requirement:checks", t.AddMinutes(1)), Tuple(Judge(["checks", "reader"], At(0, taken), At(1, new Submitted(candidate)))));
        Assert.Equal((Step.Prove, "requirement:reader", t.AddMinutes(1)),
            Tuple(Judge(["checks", "reader"], At(0, taken), At(1, new Submitted(candidate)), At(2, new Answered("checks", Outcome.Pass, null)))));
        Assert.Equal((Step.Prove, "requirement:checks", t.AddMinutes(3)),   // a new candidate is proved again
            Tuple(Judge(["checks"], At(0, taken), At(1, new Submitted(candidate)), At(2, new Answered("checks", Outcome.Pass, null)), At(3, new Submitted(candidate with { Commit = "def" })))));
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
        Assert.Equal(("main", false, null, 0, 0), (none.Line, none.Push, none.Readers, none.Owner.Count, none.Requirements.Count));
        var other = Declaration.Parse("""{ "gates": [], "sensitive": {} }""");   // sections it does not own are left alone
        Assert.Equal((none.Line, none.Push, none.Gates.Count, none.Readers), (other.Line, other.Push, other.Gates.Count, other.Readers));

        var full = Declaration.Parse("""
            { "gates": [ { "name": "checks", "run": "node tools/rebuild-checks.ts", "heavy": true, "minutes": 15 } ],
              "delivery": { "line": "release", "push": true, "readers": { "families": ["openai", "anthropic"], "minutes": 20 },
                            "owner": [ { "paths": ["canon/**"], "why": "the doctrine" } ] } }
            """);
        Assert.Equal(("release", true), (full.Line, full.Push));
        Assert.Equal(new Gate("checks", "node tools/rebuild-checks.ts", true, 15), Assert.Single(full.Gates));
        Assert.Equal(["openai", "anthropic"], full.Readers!.Families);
        Assert.Equal(["canon/**"], Assert.Single(full.Owner).Paths);
        Assert.Equal(["checks", "reader"], full.Requirements);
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
