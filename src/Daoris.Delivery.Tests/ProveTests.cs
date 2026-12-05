using Daoris.Agents;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

[Trait("Category", "Process")]
public class ProveTests
{
    static CancellationToken Bound => Rig.Bound;

    // A gate that prints sixty lines and passes only where ok.txt is in the copy; one that never ends.
    const string GateScript = "import fs from 'node:fs'; for (let i = 1; i <= 60; i++) console.log('line ' + i); "
        + "if (fs.existsSync('stray.txt') || fs.existsSync('late.txt')) { console.log('leaked'); process.exit(1); } if (fs.existsSync('ok.txt')) process.exit(0); console.log('broken: no ok.txt'); process.exit(1);";
    static readonly (string, string)[] Files = [("gate.mjs", GateScript), ("hang.mjs", "import fs from 'node:fs'; fs.writeFileSync('pid.txt', String(process.pid)); setInterval(() => {}, 1000);"), ("ok.txt", "")];
    static readonly (string, string)[] Bad = [("gate.mjs", GateScript)];

    static string Gates(string name = "checks", string script = "gate.mjs") =>
        $$"""{ "checks": [ { "name": "{{name}}", "run": "node {{script}}", "minutes": 1 } ] }""";

    /// <summary>The reading: a check of the role `reader`, whose seat the rig casts to the agent it is given.</summary>
    const string Reader = """{ "checks": [ { "name": "reader", "role": "reader", "minutes": 1 } ] }""";

    const string Both = """{ "checks": [ { "name": "checks", "run": "node gate.mjs", "minutes": 1 }, { "name": "reader", "role": "reader", "minutes": 1 } ] }""";

    static (string, string)[] Brief(string says) => [.. Files, ("AGENTS.md", "stub:say " + says)];

    /// <summary>The checks asked of a requirement (a review of it is counted apart).</summary>
    static List<(Requested Fact, RequestState State)> Asks(Rig rig, SessionId session, string requirement) => rig.Checks(session, requirement);

    static string Tree(Rig rig, string commit) => rig.Repo.Git("rev-parse", commit + "^{tree}").Trim();

    /// <summary>Every copy the repository may hold is free again: the session returns its own (Delivery never does), and Prove returned the one it took.</summary>
    static async Task Free(Rig rig)
    {
        foreach (var lease in rig.Held.Values) await rig.Slots.ReturnAsync(lease, Bound);
        await rig.Take(new SessionId("n1"));
        await rig.Take(new SessionId("n2"));
    }

    static async Task<(SessionId Run, string Commit)> Submitted(Rig rig, string file = "b.txt")
    {
        var (session, commit) = await rig.Build("work", file, "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Bound);
        return (session, commit);
    }

    [Fact]
    public async Task A_red_gate_sends_the_landing_to_build_with_the_last_forty_lines_and_a_fix_is_checked_again()
    {
        using var rig = new Rig(Gates(), files: Bad);
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        var red = rig.All(session).OfType<Red>().Single();
        var lines = red.Findings.Split('\n');
        Assert.Equal(("checks", 40, "line 22", "broken: no ok.txt"), (red.Requirement, lines.Length, lines[0], lines[^1]));
        Assert.Contains("line 1", File.ReadAllText(Directory.GetFiles(rig.LandingFolder(session)).Single()));   // the whole output is kept
        Assert.Equal((Step.Red, ""), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        Assert.IsType<Red>((await rig.Facts(session, 4))[3]);   // what a Watch hands the builder

        var fixedCommit = rig.Commit("work", "ok.txt", "");
        File.WriteAllText(Path.Combine(rig.CopyPath("work"), "stray.txt"), "uncommitted");   // neither this nor a commit after the submit reaches Prove
        rig.Commit("work", "late.txt", "after the submit");   // (it runs in a copy of its own, at the candidate)
        await rig.Delivery.LandAsync(session, Rig.Id, fixedCommit, Bound);
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(2, Asks(rig, session, "checks").Count);
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        await Free(rig);
    }

    [Fact]
    public async Task A_gates_output_names_its_copy_relative_and_the_home_as_tilde_and_a_red_on_a_gate_the_candidate_moves_says_so()
    {
        using var rig = new Rig(Gates(script: "says.cjs"), files: [("says.cjs", "console.log(process.cwd() + '/src/a.js is missing'); console.log(require('os').homedir() + '/x'); process.exit(1);")]);
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);
        var red = rig.All(session).OfType<Red>().Single();
        Assert.Equal(("src/a.js is missing\n~/x", false), (red.Findings, red.Moved));   // the one rewrite root's card uses: no machine path

        await rig.Delivery.LandAsync(session, Rig.Id, rig.Commit("work", "daoris.json", Gates(script: "other.cjs")), Bound);   // main's declaration still runs the gate
        await rig.Delivery.LookAsync(Bound);
        Assert.True(rig.All(session).OfType<Red>().Last().Moved);
    }

    [Fact]
    public async Task A_check_waits_for_the_machine_and_its_deadline_is_its_whole_minutes_from_its_admission()
    {
        using var rig = new Rig(Gates(), files: Files);
        var (session, _) = await Submitted(rig);
        await using var other = await rig.Scheduler.TakeAsync(new Ask(Ask.Check, "someone else", "tests", TimeSpan.FromMinutes(15)) { Repo = "r" }, Bound);   // something of Daoris's is held, so the measure is read
        rig.Machine.Memory = 1;
        var looking = rig.Delivery.LookAsync(Bound);
        var waiting = await rig.RowWhere(r => r.Kind == "requirement" && r.WaitsOn?.Words?.Key == MachineWords.WaitsMemory);   // it says why it waits, with its bound
        Assert.Equal((RowState.Waiting, rig.Clock.Now + TimeSpan.FromMinutes(1)), (waiting.State, waiting.Deadline));
        Assert.False(Directory.Exists(rig.LandingFolder(session)) && Directory.GetFiles(rig.LandingFolder(session)).Length > 0);   // not started without a place
        Assert.Empty(Asks(rig, session, "checks"));   // and its deadline has not begun

        rig.Clock.Now += TimeSpan.FromSeconds(30);   // it has waited, and still has its minute
        rig.Machine.Memory = 64L << 30;
        rig.Scheduler.Look();
        await looking;
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        Assert.Equal(rig.Clock.Now + TimeSpan.FromMinutes(1) + TimeSpan.FromMinutes(1), Assert.Single(Asks(rig, session, "checks")).State.Asked.Deadline);   // its minutes, and the bus's grace
    }

    [Fact]
    public async Task A_check_admitted_on_a_busy_machine_has_the_stretched_span()
    {
        using var rig = new Rig(Gates(), files: Files);
        var (session, _) = await Submitted(rig);
        rig.Machine.Idle = 0.01;   // nothing of Daoris's is held, so it is admitted whatever is read, and the processors are far short of what it needs
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(rig.Clock.Now + TimeSpan.FromMinutes(3) + TimeSpan.FromMinutes(1), Assert.Single(Asks(rig, session, "checks")).State.Asked.Deadline);   // three times its minute
    }

    [Fact]
    public async Task A_gate_past_its_minutes_goes_to_root_at_once_whose_refusal_stops_the_run()
    {
        using var slow = new Rig(Gates(script: "hang.mjs"), files: Files, minute: TimeSpan.FromMilliseconds(200));
        var (stuck, _) = await Submitted(slow);
        await slow.Delivery.LookAsync(Bound);
        Assert.Equal(Outcome.TimedOut, Assert.Single(slow.Checks(stuck, "checks")).State.End!.Outcome);
        Assert.Equal(["root"], slow.Reviews.Asked);   // not given: root's at once, with no other answerer tried first
        slow.Reviews.Give("root", new Said(Outcome.TimedOut, "nobody answered"));   // root that does not answer in time stops the session
        await slow.UntilEnded(stuck);
        Assert.Equal(Step.Stopped, slow.Delivery.Judge(stuck).Step);
        await Free(slow);
    }

    [Fact]
    public async Task A_reader_is_the_seats_agent_and_reads_the_change_in_the_copy_with_every_ask_denied_and_its_pass_lands_the_run()
    {
        using var rig = new Rig(Reader, reader: "stub-second", files: [.. Files, ("AGENTS.md", "stub:twice RED narrating first|PASS")]);
        await rig.SignIn("a");
        var (session, commit) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        var start = Assert.Single(rig.Spy.Started);
        Assert.Equal("stub-second", start.Agent.Value);   // the seat's agent
        Assert.NotEqual(rig.Held["work"].Path, start.WorkingDirectory);   // in a copy of Prove's own
        Assert.Equal((RunMode.Read, "read"), (start.Mode, File.ReadAllText(Path.Combine(rig.Home("a"), "mode"))));   // read-only by the agent's own mode
        Assert.Contains("+feature", start.Prompt);   // the change
        Assert.EndsWith("|PASS", start.Prompt);   // and the brief; only the last of the reader's messages is its verdict
        Assert.Equal(VerdictKind.Deny, (await start.AskPermission(new PermissionAsk("Write", "b.txt"), Bound)).Kind);
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        Assert.Equal(Landing.Landed, (await rig.Slots.IsOnAsync(Rig.Id, commit, "main", Bound)).Answer);
        var (_, reading) = Assert.Single(rig.Checks(session, "reader"));   // one request, bound to the change it read and ended by its own session
        Assert.Equal(("role:reader", $"r/reader@{rig.All(session).OfType<Submitted>().Single().Candidate.Change}", Outcome.Pass), (reading.Asked.Answerer, reading.Asked.Subject, reading.End!.Outcome));
        Assert.Equal("stub-second", rig.Actors.Get(reading.End.By)!.Agent);
        Assert.NotEqual(rig.Maker.Session, rig.Actors.Get(reading.End.By)!.Session);
    }

    [Fact]
    public async Task A_reader_waiting_for_the_machine_says_why_on_its_requirement_row_with_its_bound()
    {
        using var rig = new Rig(Reader, reader: "stub", files: [.. Files, ("AGENTS.md", "stub:say PASS")]);
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        var other = await rig.Scheduler.TakeAsync(new Ask(Ask.Session, "someone else", "builder/stub", TimeSpan.FromMinutes(15)) { Repo = "r" }, Bound);   // a session of Daoris's is held, so the measure is read
        rig.Machine.Memory = 1;
        var looking = rig.Delivery.LookAsync(Bound);
        var waiting = await rig.RowWhere(r => r.Id == $"{session.Value}/reader" && r.WaitsOn?.Words?.Key == MachineWords.WaitsMemory);
        Assert.Equal((RowState.Waiting, rig.Clock.Now + TimeSpan.FromMinutes(1)), (waiting.State, waiting.Deadline));   // its own minute, from its ask

        await other.DisposeAsync();
        await looking;
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Fact]
    public async Task A_reader_squeezed_in_past_its_patience_still_has_its_whole_span_on_the_bus()
    {
        using var rig = new Rig(Reader, reader: "stub", files: [.. Files, ("AGENTS.md", "stub:say PASS")]);
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        await using var other = await rig.Scheduler.TakeAsync(new Ask(Ask.Session, "someone else", "builder/stub", TimeSpan.FromMinutes(15)) { Repo = "r" }, Bound);   // a session of Daoris's is held, so the measure is read
        rig.Machine.Memory = 1;
        var asked = rig.Clock.Now;
        var looking = rig.Delivery.LookAsync(Bound);
        await rig.RowWhere(r => r.Id == $"{session.Value}/reader" && r.WaitsOn?.Words?.Key == MachineWords.WaitsMemory);

        rig.Clock.Now += TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1);   // past its minute of patience: squeezed in
        rig.Scheduler.Look();
        await looking;
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
        Assert.Equal(asked + TimeSpan.FromMinutes(1) + TimeSpan.FromMinutes(1) + TimeSpan.FromMinutes(1), Assert.Single(rig.Checks(session, "reader")).State.Asked.Deadline);   // its patience, its minute and the bus's grace
    }

    [Fact]
    public async Task A_declared_check_is_one_check_request_bound_to_the_tree_it_judged_and_ended_by_the_units_own_job()
    {
        using var rig = new Rig(Gates(), files: Files);
        var (session, commit) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        var (fact, request) = Assert.Single(rig.Checks(session, "checks"));
        Assert.Equal(("check", "check:checks", $"r/checks@{Tree(rig, commit)}", commit), (request.Asked.Kind, request.Asked.Answerer, request.Asked.Subject, fact.Commit));
        Assert.Equal((Outcome.Pass, "delivery"), (request.End!.Outcome, rig.Actors.Get(request.End.By)!.Role));
    }

    [Fact]
    public async Task A_reader_starts_as_the_seat_names_it_with_its_account_model_and_effort()
    {
        using var rig = new Rig(Reader, files: [.. Files, ("AGENTS.md", "stub:say PASS")]);
        var account = await rig.SignIn("a");
        rig.Seats = new CastOnce("reader", new Seat("reader", "machine", "stub", account.Value, "stub-large", "high"));
        rig.Open();
        var (_, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        var start = Assert.Single(rig.Spy.Started);
        Assert.Equal(("stub", account, "stub-large", "high"), (start.Agent.Value, start.Account, start.Model, start.Effort));
    }

    [Fact]
    public async Task A_review_rule_on_a_landing_adds_its_role_as_a_requirement_unless_a_declared_one_has_that_name()
    {
        using var rig = new Rig(Gates(), files: Files);
        rig.Reviews.Role = "supervisor";
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((Step.Prove, "requirement:supervisor"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));   // after the gate, the role's holder is asked
        Assert.Equal(["supervisor"], rig.Reviews.Asked);

        rig.Reviews.Give("supervisor", new Said(Outcome.Pass, null));
        await rig.UntilEnded(session);

        using var folded = new Rig(Gates(), files: Files);
        folded.Reviews.Role = "checks";   // a gate of that name: asked once, as the gate
        var (again, _) = await Submitted(folded);
        await folded.Delivery.LookAsync(Bound);
        Assert.Equal((Step.Done, 1), (folded.Delivery.Judge(again).Step, Asks(folded, again, "checks").Count));
        var listed = Assert.Single(await folded.Rows(2), r => r.Kind == "landing").Children!;   // folded, never listed twice
        Assert.Single(listed, c => c.EndsWith("checks"));
        Assert.Single(Assert.Single(await rig.Rows(3), r => r.Kind == "landing").Children!, c => c.EndsWith("supervisor"));
        Assert.Empty(folded.Reviews.Asked);
    }

    [Fact]
    public async Task A_landing_a_rule_denies_stops_the_landing_with_no_question_and_is_decided_once_at_the_landing()
    {
        using var rig = new Rig(Gates(), files: Files);
        rig.Reviews.Role = IReviews.Denied;
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(Step.Stopped, rig.Delivery.Judge(session).Step);
        Assert.Empty(rig.Reviews.Asked);   // a deny is no card
        Assert.Equal(1, rig.Reviews.Recorded);
        Assert.Single(rig.All(session).OfType<Stopped>());
    }

    [Fact]
    public async Task A_decision_that_changes_from_roots_to_a_deny_during_the_proof_never_lands_and_is_asked_for_again_to_be_recorded()
    {
        using var rig = new Rig(Gates(), files: Files);
        (rig.Reviews.Root, rig.Reviews.Then) = (true, IReviews.Denied);   // the act starts on "root"; the rule is a deny by the time the gates have session
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(Step.Stopped, rig.Delivery.Judge(session).Step);
        Assert.Empty(rig.All(session).OfType<Landed>());
        Assert.DoesNotContain(IReviews.Denied, rig.Reviews.Asked);   // no holder of "deny" is asked
        Assert.Equal(2, rig.Reviews.Recorded);   // at the act's start and where the deny was found; the gate writes the one fact
    }

    [Fact]
    public async Task A_readers_RED_returns_its_findings_and_the_requirement_row_says_who_read_and_which_tier()
    {
        using var rig = new Rig(Reader, reader: "stub-second", files: [.. Files, ("AGENTS.md", "stub:twice PASS too soon|  RED the loop never ends")]);
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal("the loop never ends", rig.All(session).OfType<Red>().Single().Findings);
        Assert.Equal(Step.Red, rig.Delivery.Judge(session).Step);
        var rows = await rig.Rows(2);
        var child = Assert.Single(rows, r => r.Kind == "requirement");
        Assert.Equal([child.Id], rows.Single(r => r.Kind == "landing").Children);
        Assert.Equal((Shape.Landing, Shape.Requirement), (rows.Single(r => r.Kind == "landing").Shape, child.Shape));
        var by = child.Detail!.Words!.Parts!["by"];
        Assert.Equal((RowState.Failed, "delivery.evidence.agent", "actor.holder", "role.reader", "stub-second"), (child.State, child.Detail.Words.Key, by.Key, by.Parts!["role"].Key, by.Args!["agent"]));
        Assert.NotNull(child.Evidence.Tier);
    }

    [Fact]
    public async Task A_gates_requirement_row_says_the_delivery_unit_checked_it_in_words_and_never_the_internal_answerer_id()
    {
        using var rig = new Rig(Gates(), files: Bad);
        await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        var child = Assert.Single(await rig.Rows(2), r => r.Kind == "requirement");
        Assert.Equal(("delivery.evidence.check", "actor.job.delivery"), (child.Detail!.Words!.Key, child.Detail.Words.Parts!["by"].Key));
        Assert.DoesNotContain("gate:", System.Text.Json.JsonSerializer.Serialize(child));
    }

    [Fact]
    public async Task A_stop_ends_the_gate_process_the_landing_holds_and_returns_its_copy()
    {
        using var rig = new Rig(Gates(script: "hang.mjs"), files: Files);
        var (session, _) = await Submitted(rig);
        var looking = rig.Delivery.LookAsync(Bound);
        string? pid = null;
        int? id;
        while ((id = GatePid.Read(pid)) is null)   // the gate writes its process id in the copy Prove took
        {
            // The copy's place is asked of git until it is known, then only its file is looked at: a git start for each look cost most of the
            // wait on a machine held by other runs.
            if (pid is null) try { pid = Path.Combine(rig.CopyPath($"prove/{session.Value}"), "pid.txt"); } catch (ArgumentOutOfRangeException) { }
            await Task.Delay(50, Bound);
        }
        var process = System.Diagnostics.Process.GetProcessById(id.Value);

        await rig.Delivery.StopAsync(session, "no longer wanted", Bound);
        await looking;
        Assert.True(process.HasExited);
        Assert.Equal(Step.Stopped, rig.Delivery.Judge(session).Step);
        await Free(rig);
    }

    [Fact]
    public async Task A_restart_during_a_review_reads_the_reply_its_request_got_meanwhile_and_asks_nothing_again()
    {
        using var rig = new Rig(Gates(), files: Files);
        var (session, commit) = await Submitted(rig);
        rig.Log(session).Append(new Requested("checks", await rig.Reviews.AskAsync(session, Rig.Id, commit, "root", "it timed out", Bound, requirement: "checks"), commit));
        rig.Reviews.Give("root", new Said(Outcome.Pass, null), commit, "checks");   // answered while no host waited

        var again = rig.Open();
        await again.LookAsync(Bound);
        Assert.Single(rig.Reviews.Asked);   // the one asked before the kill: nothing asked again
        Assert.DoesNotContain(rig.Requests(session), r => r.State.End!.Outcome == Outcome.Broken);
        Assert.Equal(Step.Done, again.Judge(session).Step);
    }

    [Fact]
    public async Task A_review_the_bus_ends_unanswered_stays_a_timeout_that_stops_the_landing_and_is_never_a_broken_answer_asked_again()
    {
        using var rig = new Rig(Gates(), files: Files);
        var (session, commit) = await Submitted(rig);
        var request = await rig.Reviews.AskAsync(session, Rig.Id, commit, "root", "nobody gave it", Bound, requirement: "checks");
        rig.Log(session).Append(new Requested("checks", request, commit));
        rig.Bus.End(request, Outcome.TimedOut, "no answer came by its deadline", rig.BusActor);

        await rig.Delivery.LookAsync(Bound);

        Assert.Equal("outcome.timedout", Assert.Single(rig.All(session).OfType<Stopped>()).Said!.Parts!["outcome"].Key);
    }

    [Fact]
    public async Task A_refusal_goes_to_root_whose_refusal_stops_the_landing_and_returns_its_copy()
    {
        using var rig = new Rig(Reader, reader: "stub", files: Brief("stub:refuse"));
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(["role:reader", "root"], rig.Requests(session).Select(r => r.State.Asked.Answerer));   // the reading refused; no other answerer is tried
        Assert.Equal((Step.Prove, "requirement:reader"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));   // its question waits, vacant where nobody holds the role

        rig.Reviews.Give("root", new Said(Outcome.TimedOut, "no answer came"));   // the answer wakes the session
        await rig.UntilEnded(session);
        var facts = rig.All(session);
        Assert.Equal([Outcome.Refused, Outcome.TimedOut], rig.Requests(session).Select(r => r.State.End!.Outcome));
        Assert.Equal(("root", (string?)null), (Assert.Single(rig.Reviews.Asked), rig.Reviews.Words.Single().Kind));   // a check passed up names no landing's kind
        var said = Assert.Single(facts.OfType<Stopped>()).Said!;
        Assert.Equal((Step.Stopped, "delivery.stop.holder", "delivery.requirement.review", "outcome.timedout"), (rig.Delivery.Judge(session).Step, said.Key, said.Parts!["requirement"].Key, said.Parts["outcome"].Key));   // its stop in the catalogue's words, the outcome worded
        await Free(rig);
    }


    [Fact]
    public async Task A_broken_answer_is_asked_again_by_the_runs_timer_after_one_four_and_sixteen_minutes_and_then_goes_to_root()
    {
        using var rig = new Rig(Reader, reader: "stub", files: Brief("I think it is fine"), bus: true);
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);   // only the bus wakes the session: no look is asked for, only the clock moves
        foreach (var (minutes, broken) in new[] { (1, 1), (4, 2), (16, 3) })
        {
            await rig.UntilFact(session, f => f is Requested { Requirement: "reader" }, broken);
            await rig.UntilDue(session, rig.Clock.Now + TimeSpan.FromMinutes(minutes));   // not before
            rig.Clock.Now += TimeSpan.FromMinutes(minutes);
        }
        await rig.UntilFact(session, f => f is Requested { Requirement: "reader" }, 5);   // the fourth is spent: root is asked

        Assert.Equal(4, Asks(rig, session, "reader").Count);
        Assert.Equal(4, Asks(rig, session, "reader").Count(a => a.State.End!.Outcome == Outcome.Broken));
        Assert.Equal(["root"], rig.Reviews.Asked);
    }

    [Theory]
    [InlineData("open")]   // the process that died had begun it: the start's look ends it as broken
    [InlineData("bus")]   // its term passed unserved and the bus ended it timed out: that is no one's refusal, so it counts as broken too
    [InlineData("answered")]   // its reply was written before the kill: it is read, and nothing more is written for it
    public async Task A_check_open_at_a_restart_is_ended_broken_and_asked_again_unless_its_reply_stands_and_a_bus_end_is_never_roots(string how)
    {
        using var rig = new Rig(Gates(), files: Files);
        var (session, commit) = await Submitted(rig);
        var request = rig.Bus.Open(new Request("check:checks", rig.Clock.Now + TimeSpan.FromMinutes(16), $"r/checks@{Tree(rig, commit)}", "check"), rig.Actors.Root);
        rig.Log(session).Append(new Requested("checks", request, commit));   // what the process that died had begun
        if (how == "bus") rig.Bus.End(request, Outcome.TimedOut, "no answer came by its deadline", rig.BusActor);
        if (how == "answered") rig.Bus.End(request, Outcome.Pass, "", rig.Actors.Root);

        var again = rig.Open();
        await again.LookAsync(Bound);
        Assert.Empty(rig.Reviews.Asked);   // never root's
        if (how == "answered")
        {
            Assert.Single(Asks(rig, session, "checks"));
            Assert.Equal(Step.Done, again.Judge(session).Step);
            return;
        }
        if (how == "open") Assert.Equal(Outcome.Broken, rig.Bus.Request(request)!.End!.Outcome);
        Assert.Single(Asks(rig, session, "checks"));   // not before the minute is out
        rig.Clock.Now += TimeSpan.FromMinutes(1);
        await again.LookAsync(Bound);
        Assert.Equal(2, Asks(rig, session, "checks").Count);
        Assert.Equal(Step.Done, again.Judge(session).Step);
    }

    [Theory]
    [InlineData("same tree", 1, 1)]
    [InlineData("replayed", 2, 1)]
    [InlineData("changed", 2, 2)]
    public async Task A_candidate_that_arrives_while_the_landing_waits_to_land_is_proved_again_only_for_what_changed(string how, int checks, int readings)
    {
        using var rig = new Rig(Both, reader: "stub", files: Brief("PASS"));
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        var other = await rig.Scheduler.TakeAsync(Ask.Key("land.r.main", "someone else"), Bound);
        var looking = rig.Delivery.LookAsync(Bound);
        await rig.UntilQueued("land.r.main", 2);   // proved, and waiting for the line

        var copy = rig.CopyPath("work");
        switch (how)
        {
            case "same tree": Repo.GitIn(copy, "commit", "-q", "--allow-empty", "-m", "again"); break;
            case "replayed": rig.Repo.Commit("c.txt", "later\n", "line moves on"); Repo.GitIn(copy, "rebase", "main"); break;
            default: rig.Commit("work", "d.txt", "more\n"); break;
        }
        await rig.Delivery.LandAsync(session, Rig.Id, Repo.GitIn(copy, "rev-parse", "HEAD").Trim(), Bound);
        await other.DisposeAsync();
        await looking;
        Assert.False(File.Exists(Path.Combine(rig.Repo.Folder, "b.txt")));   // the wait did not land the candidate it had judged
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal((checks, readings), (Asks(rig, session, "checks").Count, Asks(rig, session, "reader").Count));
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Fact]
    public async Task A_landing_the_policy_makes_roots_waits_on_its_question_as_a_fact_the_look_returning_at_once_and_the_answer_moving_the_landing_on()
    {
        using var rig = new Rig();
        rig.Reviews.Root = true;
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound).WaitAsync(TimeSpan.FromSeconds(30));   // no look awaits a holder
        Assert.Equal((Step.Prove, "requirement:root"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        Assert.Equal(RowState.NeedsYou, Assert.Single(await rig.Rows(2), r => r.Kind == "landing").State);
        Assert.Equal(["b.txt"], rig.Reviews.RootPaths);

        rig.Reviews.Give("root", new Said(Outcome.Pass, null));   // its answer wakes the session: no look is asked for
        await rig.UntilEnded(session);
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Fact]
    public async Task A_declaration_main_comes_to_refuse_holds_its_landing_on_a_requirement_nothing_meets_with_the_sentence_and_no_act_or_look_throws()
    {
        using var rig = new Rig(Gates(), files: Files);
        var session = new SessionId("refused"); await rig.Take(session);
        await rig.Delivery.LandAsync(session, Rig.Id, rig.Commit("refused", "b.txt", "feature\n"), Bound);   // the first candidate: the declaration is read, and its line written as Land
        rig.Repo.Commit("daoris.json", """{ "gates": [ { "name": "checks", "run": "node gate.mjs" } ] }""", "the old form again");

        await rig.Delivery.LandAsync(session, Rig.Id, rig.Commit("refused", "c.txt", "more\n"), Bound);   // every append refreshes the rows, which read the declaration
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal((Step.Prove, "requirement:daoris.json"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        Assert.Contains(rig.All(session).OfType<Blocked>(), b => b.Why.Contains("daoris apply"));
        Assert.DoesNotContain(rig.All(session), f => f is Landed);
    }

    [Fact]
    public async Task A_reader_seat_cast_anew_is_read_at_the_next_ask()
    {
        using var rig = new Rig(Reader, reader: "stub-second", files: Brief("RED fix it"));
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);
        rig.Seats = new CastOnce("reader", new Seat("reader", "machine", "stub", "any"));
        rig.Open();
        await rig.Delivery.LandAsync(session, Rig.Id, rig.Commit("work", "c.txt", "more\n"), Bound);
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal(["stub-second", "stub"], rig.Spy.Started.Select(s => s.Agent.Value));
    }

    [Fact]
    public async Task A_rename_names_both_paths_to_the_policy_so_moving_the_declaration_away_is_judged_as_changing_it()
    {
        using var rig = new Rig("{ \"checks\": [] }\n");
        var session = new SessionId("rename"); await rig.Take(session);
        var copy = rig.CopyPath("rename");
        Repo.GitIn(copy, "mv", "daoris.json", "daoris.old.json");
        Repo.GitIn(copy, "commit", "-q", "-m", "move the declaration");
        await rig.Delivery.LandAsync(session, Rig.Id, Repo.GitIn(copy, "rev-parse", "HEAD").Trim(), Bound);
        await rig.Delivery.LookAsync(Bound);
        Assert.Equal(["daoris.json", "daoris.old.json"], rig.Reviews.RootPaths);
    }

    [Fact]
    public async Task A_yes_to_the_question_about_one_candidate_never_passes_the_next_whose_question_is_its_own()
    {
        using var rig = new Rig();
        rig.Reviews.Root = true;
        var (session, first) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);   // root is asked about the first candidate
        await rig.Delivery.LandAsync(session, Rig.Id, rig.Commit("work", "c.txt", "more\n"), Bound);
        await rig.Delivery.LookAsync(Bound);   // and about the second, while the first's is open

        Assert.Equal(Delivery.Withdrawn, rig.Reviews.RequestOf("root", first).End!.Evidence);   // the new candidate ended the old one's request
        rig.Reviews.Give("root", new Said(Outcome.Pass, "the first is fine"), first);   // a yes to the first, too late
        await rig.Delivery.LookAsync(Bound);

        Assert.Equal((Step.Prove, "requirement:root"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        Assert.Equal([Outcome.Refused, (Outcome?)null], rig.Requests(session, "root").Select(r => r.State.End?.Outcome));   // the first's end stands as withdrawn; the second's is open
    }

    [Theory]
    [InlineData(Outcome.Pass)]   // yes passes the check
    [InlineData(Outcome.Red)]   // no is a red to Build (Work maps a no on a check once, from either channel)
    public async Task Root_answering_a_check_not_given_passes_it_on_a_yes_and_sends_the_change_back_as_a_red_on_a_no(Outcome said)
    {
        var yes = said == Outcome.Pass;
        using var rig = new Rig(Reader, files: Brief("PASS"));   // nobody is seated: the check is not given
        await rig.SignIn("a");
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);
        var (_, ifYes, ifNo, _) = Assert.Single(rig.Reviews.Words);
        Assert.NotEqual(ifYes, ifNo);
        Assert.Empty(rig.Spy.Started);   // a signed-in agent is never started for a seat nobody holds
        Assert.Equal(["root"], rig.Reviews.Asked);

        rig.Reviews.Give("root", new Said(said, yes ? null : "not good enough"));
        await rig.UntilFact(session, f => f is Landed or Stopped or Red);
        Assert.Equal(yes ? Step.Done : Step.Red, rig.Delivery.Judge(session).Step);
        if (!yes) Assert.Equal(("reader", "not good enough"), (rig.All(session).OfType<Red>().Single().Requirement, rig.All(session).OfType<Red>().Single().Findings));
    }

    [Fact]
    public async Task Root_answering_one_check_not_given_passes_that_check_only_and_the_other_still_waits_for_root()
    {
        using var rig = new Rig(@"{ ""checks"": [ { ""name"": ""reader"", ""role"": ""reader"" }, { ""name"": ""second"", ""role"": ""reader"" } ] }");
        var (session, commit) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        rig.Reviews.Give("root", new Said(Outcome.Pass, null), commit, "reader");
        await rig.UntilFact(session, f => f is Requested { Requirement: "second" });

        Assert.Equal(["root", "root"], rig.Reviews.Asked);   // the second is root's own question, never the first's answer
        Assert.Equal((Step.Prove, "requirement:second"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
    }

    [Fact]
    public async Task A_reading_from_the_runs_own_session_is_never_a_pass()
    {
        using var rig = new Rig(Reader, reader: "stub-second", files: Brief("PASS"));
        await rig.SignIn("a");
        rig.WrapActors = actors => new SameSession(actors, rig.Maker);   // the reader answers from the session that made the work
        rig.Open();
        var (session, _) = await Submitted(rig);
        await rig.Delivery.LookAsync(Bound);

        Assert.Single(rig.Spy.Started);
        Assert.DoesNotContain(rig.Requests(session), r => r.State.End?.Outcome == Outcome.Pass);
        Assert.Equal(["root"], rig.Reviews.Asked);   // not given: root's
        Assert.Equal((Step.Prove, "requirement:reader"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
    }

    // The builder's `run_check`: a gate the line declares at the main checkout's committed head, session by name in the session's copy with that command (the copy's own
    // `daoris.json` changes nothing), keeping no log a session's row would show as its gate's; a name it does not declare is refused, naming those it does.
    [Fact]
    public async Task A_declared_check_runs_by_name_in_the_runs_copy_with_mains_command_and_an_undeclared_name_is_refused_naming_the_declared_ones()
    {
        using var rig = new Rig(Gates(), files: Bad);
        var session = new SessionId("work"); var path = (await rig.Take(session)).Path;
        File.WriteAllText(Path.Combine(path, "daoris.json"), """{ "checks": [ { "name": "checks", "run": "node -e 0" } ] }""");
        var red = await rig.Delivery.CheckAsync(session, Rig.Id, path, "checks", TimeSpan.FromMinutes(1), Bound);
        Assert.Equal((Outcome.Red, "broken: no ok.txt", false), (red.Outcome, red.Output.Split('\n')[^1], Directory.Exists(rig.LandingFolder(session))));
        rig.Commit("work", "ok.txt", "");
        Assert.Equal(Outcome.Pass, (await rig.Delivery.CheckAsync(session, Rig.Id, path, "checks", TimeSpan.FromMinutes(1), Bound)).Outcome);
        Assert.Contains("checks", (await Assert.ThrowsAsync<ArgumentException>(() => rig.Delivery.CheckAsync(session, Rig.Id, path, "deploy", TimeSpan.FromMinutes(1), Bound))).Message);
    }

    [Fact]
    public async Task A_declared_check_that_waited_for_the_machine_still_has_its_whole_timeout_and_its_answer_says_how_long_it_waited()
    {
        using var rig = new Rig(Gates(), files: Bad);
        var session = new SessionId("work"); var path = (await rig.Take(session)).Path;
        rig.Commit("work", "ok.txt", "");
        await using var other = await rig.Scheduler.TakeAsync(new Ask(Ask.Check, "someone else", "tests", TimeSpan.FromMinutes(15)) { Repo = "r" }, Bound);
        rig.Machine.Memory = 1;
        var running = rig.Delivery.CheckAsync(session, Rig.Id, path, "checks", TimeSpan.FromMinutes(1), Bound);
        await rig.Clock.UntilWaiting(rig.Clock.Now + Scheduler.Beat, Bound);   // it waits on the measure: the one timer is set

        rig.Clock.Now += TimeSpan.FromSeconds(50);   // most of its minute is gone, in the queue
        rig.Machine.Memory = 64L << 30;
        rig.Scheduler.Look();
        var ran = await running;
        Assert.Equal(Outcome.Pass, ran.Outcome);   // the timeout covers the run alone
        Assert.Contains("waited 50 seconds", ran.Output);
    }
}
