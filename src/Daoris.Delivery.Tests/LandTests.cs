using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

[Trait("Category", "Process")]
public class LandTests
{
    static CancellationToken Bound => Rig.Bound;

    // A gate that fails only where both x.txt and y.txt are in the copy: two changes each green alone, red together.
    const string Together = "import fs from 'node:fs'; if (fs.existsSync('x.txt') && fs.existsSync('y.txt')) { console.log('x and y together'); process.exit(1); }";
    const string Checks = """{ "checks": [ { "name": "checks", "run": "node gate.mjs", "minutes": 1 } ] }""";

    [Fact]
    public async Task A_line_that_moved_gets_its_merge_proved_again_and_a_red_there_does_not_land()
    {
        using var rig = new Rig(Checks, files: [("gate.mjs", Together)]);
        var (session, _) = await rig.Build("work", "y.txt", "y\n");
        var commit = rig.Commit("work", "daoris.json", Checks.Replace("gate.mjs", "other.mjs"));   // the builder moves the gate too: the line's declaration runs it all the same
        var moved = rig.Repo.Commit("x.txt", "x\n", "the line moves on");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LookAsync(Bound);

        var red = Assert.Single(rig.All(session).OfType<Red>());
        Assert.Equal((true, true), (red.Findings.Contains("x and y together"), red.Moved));   // a red on the merge says the gate was moved, as one on the change does
        Assert.Equal((Step.Red, ""), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        Assert.Equal(moved, rig.Repo.Git("rev-parse", "main").Trim());
        Assert.Empty(rig.All(session).OfType<Landed>());
    }

    [Fact]
    public async Task A_line_that_moves_after_the_re_proof_is_proved_again_and_only_the_proved_tree_lands()
    {
        using var rig = new Rig(Checks, files: [("gate.mjs", "console.log('ok');")]);
        var moves = 0;
        rig.Wrap = inner => new MovingCopies(inner, () => { if (moves++ == 0) rig.Repo.Commit("z.txt", "z\n", "a commit from outside, between the proof and the land"); });
        rig.Open();
        var (session, commit) = await rig.Build("work", "y.txt", "y\n");
        rig.Repo.Commit("x.txt", "x\n", "the line moves on");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        var proved = rig.Checks(session, "merge:checks").Select(c => c.State.Asked.Subject[(c.State.Asked.Subject.LastIndexOf('@') + 1)..]).ToList();
        Assert.Equal(2, proved.Count);   // the first proof, then the one for the line as the outside commit left it
        Assert.Equal(rig.Repo.Git("rev-parse", "main^{tree}").Trim(), proved[^1]);
        Assert.True(File.Exists(Path.Combine(rig.Repo.Folder, "z.txt")) && File.Exists(Path.Combine(rig.Repo.Folder, "y.txt")));
        Assert.Equal(rig.Repo.Git("rev-parse", "main^1").Trim(), rig.All(session).OfType<Landed>().Single().Before);   // the line's tip the merge was proved on: what landed is read from it
    }

    // Passes on the change alone; where the line's x.txt is in the copy too (the merge result) it writes its process id and never ends.
    const string HangsAsMerged = "import fs from 'node:fs'; if (fs.existsSync('x.txt') && fs.existsSync('y.txt')) { fs.writeFileSync('pid.txt', String(process.pid)); setInterval(() => {}, 1000); } else process.exit(0);";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the owner's stop at Land: sent back to its builder, never landed
    public async Task A_stop_during_the_gates_on_the_merge_ends_their_process_and_lands_nothing(bool owner)
    {
        using var rig = new Rig(Checks, files: [("gate.mjs", HangsAsMerged)], minute: TimeSpan.FromMinutes(30));   // the gate's own deadline is far off: only the stop can end it
        var (session, commit) = await rig.Build("work", "y.txt", "y\n");
        var moved = rig.Repo.Commit("x.txt", "x\n", "the line moves on");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        var looking = rig.Delivery.LookAsync(Bound);
        string? pid = null;
        int? id;
        while ((id = GatePid.Read(pid)) is null)   // the gate writes its process id in the copy the merge result is proved in
        {
            if (pid is null) try { pid = Path.Combine(rig.CopyPath($"prove/{session.Value}"), "pid.txt"); } catch (ArgumentOutOfRangeException) { }
            await Task.Delay(50, Bound);
        }
        var process = System.Diagnostics.Process.GetProcessById(id.Value);

        if (owner) Assert.Null((await rig.Delivery.Rows.PressAsync(new Press(session.Value, "stop", null, null, rig.Actors.Owner), Bound)).Refusal);
        else await rig.Delivery.StopAsync(session, "no longer wanted", Bound);
        await looking;
        await rig.Delivery.LookAsync(Bound);   // a look after it lands nothing either
        Assert.True(process.HasExited);
        Assert.Equal(owner ? Step.Red : Step.Stopped, rig.Delivery.Judge(session).Step);
        Assert.Empty(rig.All(session).OfType<Landed>());
        Assert.Equal(moved, rig.Repo.Git("rev-parse", "main").Trim());
    }

    [Fact]
    public async Task A_conflict_goes_back_to_the_builder_with_its_paths_and_asks_no_owner()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "a.txt", "theirs\n");
        var edit = rig.Repo.Commit("a.txt", "ours\n", "line edit");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LookAsync(Bound);

        var red = Assert.Single(rig.All(session).OfType<Red>());
        Assert.Contains("a.txt", red.Findings);
        Assert.Contains(edit[..8], red.Findings);   // where the line stands now: what to rebase onto
        Assert.Equal((Step.Red, ""), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        Assert.Empty(rig.Reviews.Asked);

        // The builder rebases and submits again: the session lands.
        var copy = rig.CopyPath("work");
        Repo.GitIn(copy, "merge", "-X", "theirs", "main");
        await rig.Delivery.LandAsync(session, Rig.Id, Repo.GitIn(copy, "rev-parse", "HEAD").Trim(), Bound);
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Fact]
    public async Task A_conflict_still_there_after_the_rebases_waits_on_the_supervisors_question_with_the_paths_and_never_lands()
    {
        using var rig = new Rig();
        var (session, commit) = await rig.Build("work", "a.txt", "theirs\n");
        var edit = rig.Repo.Commit("a.txt", "ours\n", "line edit");
        for (var i = 0; i < 3; i++)
        {
            await rig.Delivery.LandAsync(session, Rig.Id, i == 0 ? commit : rig.Commit("work", "a.txt", "theirs " + i + "\n"), Bound);
            await rig.Delivery.LookAsync(Bound);
        }

        Assert.Equal(2, rig.All(session).OfType<Red>().Count());
        var waiting = rig.Delivery.Judge(session);
        Assert.Equal((Step.Land, "conflict"), (waiting.Step, waiting.On));
        Assert.Equal(edit, rig.Repo.Git("rev-parse", "main").Trim());
        Assert.Equal("a.txt", rig.All(session).OfType<Blocked>().Last().Paths.Single());
        Assert.Equal(["supervisor"], rig.Reviews.Asked);   // the line's supervisor: where nobody supervises, its question waits vacant until its exit reaches the owner
        Assert.IsType<Deciding>(rig.All(session).Last());
    }

    /// <summary>A session whose first two submits conflicted and a third that does too: the tries are spent and the decision is asked.</summary>
    static async Task<(SessionId Run, string Edit)> SpentRebases(Rig rig)
    {
        var (session, commit) = await rig.Build("work", "a.txt", "theirs\n");
        var edit = rig.Repo.Commit("a.txt", "ours\n", "line edit");
        for (var i = 0; i < 3; i++)
        {
            await rig.Delivery.LandAsync(session, Rig.Id, i == 0 ? commit : rig.Commit("work", "a.txt", "theirs " + i + "\n"), Bound);
            await rig.Delivery.LookAsync(Bound).WaitAsync(TimeSpan.FromSeconds(60));   // no look awaits the decision
        }
        return (session, edit);
    }

    [Fact]
    public async Task The_supervisor_is_asked_after_the_rebases_with_what_yes_and_no_do_and_its_yes_given_later_wakes_the_landing_for_another_try()
    {
        using var rig = new Rig();
        var (session, _) = await SpentRebases(rig);
        Assert.Equal((Step.Land, "conflict"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));

        rig.Reviews.Give("supervisor", new Said(Outcome.Pass, "one more"));   // the answer wakes the session: no look is asked for
        await rig.UntilFact(session, f => f is Red { Requirement: "conflict" }, 3);
        Assert.Equal(["supervisor"], rig.Reviews.Asked);
        var (why, ifYes, ifNo, kind) = Assert.Single(rig.Reviews.Words);
        Assert.Equal(("land", true), (kind, why.Contains("a.txt")));   // the one question Delivery asks as a landing's decision
        Assert.Contains("rebase", ifYes);
        Assert.Contains("stops", ifNo);
        Assert.Equal(3, rig.All(session).OfType<Red>().Count(r => r.Requirement == "conflict"));
        Assert.Equal((Step.Red, ""), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));

        var copy = rig.CopyPath("work");   // the builder rebases this time
        Repo.GitIn(copy, "merge", "-X", "theirs", "main");
        await rig.Delivery.LandAsync(session, Rig.Id, Repo.GitIn(copy, "rev-parse", "HEAD").Trim(), Bound);
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Fact]
    public async Task The_decision_is_put_to_its_answerer_even_when_a_review_of_the_same_role_passed_on_the_same_candidate()
    {
        using var rig = new Rig();
        (rig.Reviews.Role, rig.Reviews.Roles["supervisor"]) = ("supervisor", new Said(Outcome.Pass, "fine"));   // the policy's review passes at once
        var (session, _) = await SpentRebases(rig);

        Assert.Single(rig.Reviews.Words, w => w.Kind == "land");
        Assert.Contains(rig.All(session), f => f is Deciding);
    }

    [Fact]
    public async Task A_no_from_the_supervisor_stops_the_landing_with_the_reason_and_lands_nothing()
    {
        using var rig = new Rig();
        rig.Reviews.Roles["supervisor"] = new Said(Outcome.Red, "not worth another round");
        var (session, edit) = await SpentRebases(rig);

        Assert.Equal(["supervisor"], rig.Reviews.Asked);   // the owner is the final exit, not asked while the supervisor answers
        var stopped = Assert.Single(rig.All(session).OfType<Stopped>());
        Assert.Contains("not worth another round", stopped.Reason);
        Assert.Equal(("delivery.stop.conflict", "a.txt"), (stopped.Said!.Key, stopped.Said.Args!["paths"]));   // the story says it in the catalogue's words
        Assert.Equal(Step.Stopped, rig.Delivery.Judge(session).Step);
        Assert.Empty(rig.All(session).OfType<Landed>());
        Assert.Equal(edit, rig.Repo.Git("rev-parse", "main").Trim());
    }

    const string NoBad = "import fs from 'node:fs'; if (fs.existsSync('bad.txt')) { console.log('bad'); process.exit(1); }";

    [Fact]
    public async Task Only_conflicts_in_a_row_count_toward_the_rebases_and_a_restart_keeps_the_count()
    {
        using var rig = new Rig(Checks, files: [("gate.mjs", NoBad)]);
        var (session, commit) = await rig.Build("work", "a.txt", "theirs\n");
        rig.Repo.Commit("a.txt", "ours\n", "line edit");
        var copy = rig.CopyPath("work");
        async Task Submit(string commit, Delivery? at = null)
        {
            await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
            await (at ?? rig.Delivery).LookAsync(Bound);
        }

        await Submit(commit);   // conflicts
        await Submit(rig.Commit("work", "bad.txt", "x"));   // red on its gate, not a conflict: the count starts again
        Repo.GitIn(copy, "rm", "-q", "bad.txt");
        Repo.GitIn(copy, "commit", "-q", "-m", "fix");
        await Submit(Repo.GitIn(copy, "rev-parse", "HEAD").Trim());   // conflicts
        var again = rig.Open();   // a restart in the middle of the count
        await Submit(rig.Commit("work", "a.txt", "theirs 2\n"), again);   // conflicts: the second in a row, still sent back

        Assert.Equal(3, rig.All(session).OfType<Red>().Count(r => r.Requirement == "conflict"));
        Assert.Empty(rig.All(session).OfType<Blocked>());
        Assert.Empty(rig.Reviews.Asked);
        Assert.Equal((Step.Red, ""), (again.Judge(session).Step, again.Judge(session).On));

        await Submit(rig.Commit("work", "a.txt", "theirs 3\n"), again);   // the third in a row: out of tries
        Assert.Equal((Step.Land, "conflict"), (again.Judge(session).Step, again.Judge(session).On));
    }

    [Fact]
    public async Task A_generated_file_that_differs_does_not_block_or_conflict_and_the_line_keeps_its_copy()
    {
        using var rig = new Rig("""{ "delivery": { "generated": ["*.lock"] } }""", files: [("api.lock", "base\n")]);
        var (session, _) = await rig.Build("work", "api.lock", "theirs\n");
        var commit = rig.Commit("work", "b.txt", "feature\n");
        rig.Repo.Commit("api.lock", "ours\n", "the line regenerates it");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        Assert.Empty(rig.All(session).OfType<Red>());
        Assert.Equal("ours\n", File.ReadAllText(Path.Combine(rig.Repo.Folder, "api.lock")));
        Assert.True(File.Exists(Path.Combine(rig.Repo.Folder, "b.txt")));
    }
}
