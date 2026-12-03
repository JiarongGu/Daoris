using System.Reflection;
using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;

namespace Daoris.Lines.Tests;

[Trait("Category", "Process")]
public class LinesTests
{
    static CancellationToken Bound => World.Bound;

    /// <summary>A line's state from its facts, after its start.</summary>
    static LineState Of(params LineFact[] facts) =>
        LineState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (LineFact)new Started("r", "T", "B", "A", "base", "c", "p", "stub", "main"))));

    [Fact]
    public async Task A_line_builds_with_the_agent_the_builder_row_casts_and_with_the_default_builder_where_no_row_covers_it()
    {
        using var world = new World(max: 2);
        world.SignInQuiet();
        var plain = await world.Lines.StartAsync(await world.Quest("Add a", "stub:say done"), World.Id, Bound);
        world.BuilderCast = new Seat("builder", "machine", "stub-quiet", "any");
        var cast = await world.Lines.StartAsync(await world.Quest("Add b", "stub:say done"), World.Id, Bound);

        Assert.Equal("stub", world.Facts(plain).OfType<Started>().Single().Agent);
        Assert.Equal(("stub-quiet", "stub-quiet"), (world.Facts(cast).OfType<Started>().Single().Agent, world.Facts(cast).OfType<PartOpened>().First().Agent));
    }

    [Fact]
    public async Task A_log_of_the_old_shape_under_the_old_folder_is_not_read_and_a_start_names_its_log_branch_and_copy_holder_by_the_one_id()
    {
        using var world = new World(max: 1);
        var old = Path.Combine(world.Scratch.Sub("lines-state"), "lines");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "q-old.jsonl"), """{"seq":1,"at":"2026-01-01T00:00:00+00:00","fact":{"type":"started","quest":"q-old","repo":"r","run":"run-0","branch":"q-old","title":"T","brief":"B","askWords":"A","base":"b","copyId":"c","copyPath":"p","agent":"stub"}}""" + Environment.NewLine);
        world.Reopen();
        Assert.Throws<ArgumentException>(() => world.Lines.Facts(new SessionId("q-old")));   // no reader of the old shape: the old home's sessions are lost

        var quest = await world.Quest("Add b", "stub:wait");
        var line = await world.Lines.StartAsync(quest, World.Id, Bound);
        Assert.Matches("^s-[0-9a-f]{8}$", line.Value);
        Assert.Equal((true, 0), (File.Exists(Path.Combine(world.Scratch.Sub("lines-state"), "sessions", line.Value + ".jsonl")), world.Landings().Length));   // no commit, no landing log
        Assert.Contains($"refs/heads/{line.Value}", world.Repo.Git("worktree", "list", "--porcelain"));   // the session took its copy itself: its branch is its id
        Assert.Equal(line.Value, world.Actors.Get(world.Facts(line).OfType<PartOpened>().First().Actor!)!.Session);   // the part's actor serves the session by its id
    }

    [Theory]
    [InlineData(Landing.NotLanded)]
    [InlineData(Landing.Unknown)]
    public async Task A_landing_whose_proof_says_the_line_does_not_hold_the_commit_never_exits_the_session_as_landed(Landing proof)
    {
        using var world = new World(max: 1);
        world.SeenCopies.Says = proof;   // what Lines is told, whatever Delivery landed
        var quest = await world.Quest("Add b", "stub:build b.txt feature");
        var line = await world.Lines.StartAsync(quest, World.Id, Bound);
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the commit submitted");
        await world.Delivery.LookAsync(Bound);

        await world.Until(line, f => f.OfType<Waits>().Any(), "the refused exit is a wait");
        Assert.Contains((quest, World.Id), world.Work.Open());
        Assert.NotEqual(RowState.Done, (await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}")).State);
        Assert.DoesNotContain(world.Facts(line), f => f is Closed);
    }

    [Fact]
    public async Task Starting_a_session_that_exited_is_done_at_once_it_writes_no_second_exit_and_is_not_tried_again()
    {
        using var world = new World(max: 1);
        var session = await world.Quest("Add b", "stub:wait");
        await world.Work.ExitAsync(session, null, "not wanted", world.Actors.Owner, Bound);

        await world.Lines.StartPart(session, World.Id).WaitAsync(TimeSpan.FromSeconds(30));   // no wait is set by the clock, which never moves here

        Assert.Empty(world.Logged);   // a second exit would be refused and logged
        await Assert.ThrowsAsync<WorkRefusedException>(() => world.Work.ExitAsync(session, null, "another", world.Actors.Owner, Bound));   // the first exit stands
        Assert.Equal("not wanted", (await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{session.Value}")).Detail!.Authored);
    }

    [Fact]
    public async Task A_session_whose_first_part_cannot_open_for_want_of_an_account_is_not_exited_and_its_builder_opens_once_an_account_is_ready()
    {
        using var world = new World(max: 1);
        world.Accounts.Switch(world.A, false);   // no account is ready at its start
        var session = await world.Quest("Add b", "stub:wait");
        var began = world.Clock.Now;

        await world.Lines.StartPart(session, World.Id).WaitAsync(TimeSpan.FromSeconds(30));
        await world.Until(session, f => f.OfType<Waits>().Any(), "the line waits to be placed");

        Assert.Contains((session, World.Id), world.Work.Open());   // given up by nobody: the line's own timer is the one retry
        world.Accounts.Switch(world.A, true);
        await world.UntilDue(session, began + Line.Backoff(1));
        world.Clock.Now = began + Line.Backoff(1);
        await world.Until(session, f => f.OfType<PartOpened>().Any(), "the builder opens");
        Assert.Contains((session, World.Id), world.Work.Open());
    }

    [Fact]
    public async Task A_restarted_home_does_not_resume_the_log_of_a_session_that_exited_while_it_resumes_one_still_open()
    {
        using var world = new World();
        var gone = await world.Start("Add b", "stub:hold");   // the first turn is held until `release` exists
        var kept = await world.Start("Add c", "stub:hold");
        await world.Until(gone, f => f.OfType<PartOpened>().Any(), "the part opened");
        await world.Until(kept, f => f.OfType<PartOpened>().Any(), "the other part opened");
        await world.Work.ExitAsync(gone, null, "not wanted", world.Actors.Owner, Bound);   // the ledger says it is over; the line's log does not yet

        world.Reopen();
        await world.Until(kept, f => f.OfType<PartOpened>().Count() == 2, "the open session's part opened again");   // resumed: its lost part ended first

        Assert.Equal((1, 1), (world.Facts(kept).OfType<PartEnded>().Count(), world.Facts(gone).OfType<PartOpened>().Count()));
        Assert.DoesNotContain(world.Facts(gone), f => f is PartEnded);   // never resumed: nothing was written to its log
    }

    [Fact]
    public async Task A_say_the_builder_left_open_is_withdrawn_when_the_landing_is_seen_while_the_quests_close_still_waits()
    {
        using var world = new World(max: 1);
        var landing = await new Leases(new FileStore(world.Scratch.Sub("leases")), world.Clock).TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);   // the run waits for its line: delivery asks for the land at once, and would land before the say stands
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Work.HoldExit = close.Task;   // the close under the line's lock does not return
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");
        Assert.Equal("told", await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "done, I think" }, Bound));
        var said = world.Questions(line).Single();

        await landing.DisposeAsync();
        await world.Delivery.LookAsync(Bound);
        await world.Until(line, f => f.OfType<LandedOn>().Any(), "the landing seen");
        Assert.Equal("withdrawn by its asker", (await world.Work.HeardAsync(said, Bound).WaitAsync(TimeSpan.FromSeconds(20))).Words);   // a wait that must end: a hang is the failure
        Assert.DoesNotContain(world.Facts(line), f => f is Closed);

        close.SetResult();
        await world.Until(line, f => f.OfType<Closed>().Any(), "the line closed");
    }

    [Fact]
    public async Task A_session_that_exited_is_not_started_and_no_line_or_copy_is_made_for_it()
    {
        using var world = new World(max: 1);
        var session = await world.Quest("Add b", "stub:wait");
        await world.Work.ExitAsync(session, null, "not wanted", world.Actors.Owner, Bound);

        await Assert.ThrowsAsync<InvalidOperationException>(() => world.Lines.StartAsync(session, World.Id, Bound));
        Assert.Throws<ArgumentException>(() => world.Lines.Facts(session));
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), Bound);   // the one copy this repository may hold was never taken
    }

    [Fact]
    public async Task An_ask_becomes_a_quest_and_a_line_the_builder_commits_the_run_lands_it_returns_the_copy_and_the_quest_is_done()
    {
        using var world = new World(max: 1);
        var landing = await new Leases(new FileStore(world.Scratch.Sub("leases")), world.Clock).TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);   // the run waits for its line: delivery asks for the land at once, and would land before the say stands
        var quest = await world.Quest("Add b", "stub:build b.txt feature");
        var line = await world.Lines.StartAsync(quest, World.Id, Bound);
        Assert.Equal(line, await world.Lines.StartAsync(quest, World.Id, Bound));   // heard again: nothing more starts

        await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");
        Assert.Equal((Step.Land, 1, 1), (world.Delivery.Judge(line).Step, world.Facts(line).OfType<Started>().Count(), Directory.GetFiles(Path.Combine(world.Scratch.Sub("runs"), "landings"), "*.jsonl").Length));   // one line, one run
        Assert.Equal("told", await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "done, I think" }, Bound));   // left open
        await landing.DisposeAsync();
        await world.Delivery.LookAsync(Bound);   // the run proves nothing here (no gate is declared), lands the candidate and returns the copy
        var done = await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}" && r.State == RowState.Done);

        Assert.Equal((RowState.Done, Step.Done), (done.State, world.Delivery.Judge(line).Step));
        Assert.Equal(("feature", Landing.Landed), (File.ReadAllText(Path.Combine(world.Repo.Folder, "b.txt")), (await world.Copies.IsOnAsync(World.Id, world.Facts(line).OfType<Submitted>().Single().Commit, "main", Bound)).Answer));
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), Bound);   // the one copy this repository may hold was returned

        var row = await World.RowWhere(world.Lines.Rows, r => r.Kind == "line" && r.State == RowState.Done);
        var part = await World.RowWhere(world.Lines.Rows, r => r.Kind == "part" && r.State == RowState.Done);
        Assert.Equal(("Add b", part.Id, "stub-small", "a"), (row.Title.Authored, row.Children.Single(), part.Evidence.Tier, part.Detail!.Words!.Args!["account"]));
        Assert.Equal("built b.txt", world.Facts(line).OfType<TurnEnded>().Single().Last);   // the whole last message, said in several chunks
        var landed = await World.RowWhere(world.Lines.Rows, r => r.Kind == "change" && r.Class == "file" && r.Subject == line.Value);   // read from the landed commit, its copy returned
        Assert.Equal(("b.txt", 1L), (landed.Title.Authored, landed.Figures!["added"]));
        await world.Until(line, _ => world.Repo.Git("branch", "--list", line.Value).Trim() == "", "the landed line's branch removed");
        Assert.Equal("withdrawn by its asker", (await world.Work.HeardAsync(world.Questions(line).Single(), Bound)).Words);   // the landing withdrew the builder's say still open
    }

    [Theory]
    [InlineData("daoris.json", "requirement:owner")]   // the home's seed row puts a change to the declaration to the owner
    [InlineData("b.txt", "")]
    public async Task A_landing_asks_the_owner_where_the_home_risk_record_names_a_file_the_change_touches_and_not_otherwise(string file, string on)
    {
        using var world = new World(max: 1);
        var line = await world.Start("Change " + file, $"stub:build {file} feature");
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");
        await world.Delivery.LookAsync(Bound);
        Assert.Equal(on, world.Delivery.Judge(line).On);
        if (on != "")   // and the owner's card exists, saying the settings named the files
            Assert.Equal("work.land.detail.paths", (await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou)).Detail!.Words!.Key);
    }

    [Theory]
    [InlineData("checks", "b.txt is wrong.")]
    [InlineData("checks", "checks fails on the merge with 'main' (at 0a1b2c3d), though it passed on the change alone:")]   // no answer goes before it
    [InlineData("route", "stub/land says it was abandoned: closed, and the supervisor allowed another try. Revise the change and submit it again.")]
    public async Task A_reds_findings_reach_the_idle_builder_once_and_its_fix_is_submitted_as_a_new_candidate(string requirement, string findings)
    {
        using var world = new World();  var landing = await new Leases(new FileStore(world.Scratch.Sub("leases")), world.Clock).TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);   // the run waits for its line, as the delivery now wakes it at once: the red reaches the builder first
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        var first = world.Facts(line).OfType<Submitted>().Single().Commit;

        world.Delivery.Inject(new Red(requirement, findings + "\nstub:build fix.txt fixed"));
        await world.Until(line, f => f.OfType<Submitted>().Count() == 2, "the fix submitted");

        var facts = world.Facts(line);
        Assert.StartsWith($"{requirement} is red: {findings}", Assert.Single(facts.OfType<Said>(), s => s.By == "delivery").Words);   // told once
        Assert.Single(facts.OfType<Delivered>());
        Assert.Equal("2", world.Turns(line));
        Assert.NotEqual(first, facts.OfType<Submitted>().Last().Commit);

        await landing.DisposeAsync(); await world.Delivery.LookAsync(Bound);
        await World.RowWhere(world.WorkRows("quest"), r => r.State == RowState.Done);
        Assert.True(File.Exists(Path.Combine(world.Repo.Folder, "fix.txt")) && File.Exists(Path.Combine(world.Repo.Folder, "b.txt")));
    }

    [Fact]
    public async Task A_turn_with_no_commit_gets_one_word_and_two_in_a_row_ask_the_build_supervisor_and_say_so_when_nobody_answers()
    {
        using var world = new World();
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Requested>().Any(), "the line's wait");

        var facts = world.Facts(line);
        Assert.Equal((2, 1), (facts.OfType<TurnEnded>().Count(), facts.OfType<Delivered>().Count()));
        Assert.Equal(Line.NudgeKey, facts.OfType<Said>().Single(s => s.By == "lines").Key);   // one nudge, which its story line words by what it reminded of
        Assert.Null(Assert.Single(facts.OfType<Requested>()).Question);   // nobody is seated: said at once, and nothing is put to Work
        Assert.Equal("2", world.Turns(line));   // nothing went on silently after the ask

        var opening = facts.OfType<TurnEnded>().First().Last;   // the stub echoes the first prompt
        foreach (var told in new[] { "not your memory", "\"Think\"", "branch `" + line.Value + "`", "Add a file.", "Only think about it." })
            Assert.Contains(told, opening);
        Assert.Contains(Line.NudgeWords, facts.OfType<TurnEnded>().Last().Last);
        Assert.Equal("lines.waits.nobody", (await World.RowWhere(world.Lines.Rows, r => r.Kind == "line" && r.State == RowState.NeedsYou)).WaitsOn!.Words!.Key);
        var context = await World.RowWhere(world.Lines.Rows, r => r.Id == $"context/{line.Value}/1");
        Assert.Equal([$"context/{line.Value}/1/brief", $"context/{line.Value}/1/tools", $"context/{line.Value}/1/own"], context.Children);   // the nudge is Daoris's own words, with the brief: the owner said none

        var counted = World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.Figures?.GetValueOrDefault("questions-earlier") == 1);   // watched from before, the line quiet: Work's change counts it
        for (var i = 0; i < 21; i++) await world.Work.AnswerAsync(await world.Work.AskAsync(new Question($"t{i}", "m", null, true, "?", "y", "n", "l", "h", world.Clock.Now.AddHours(1), line.Value) { ActKind = Daoris.Access.Call.Run }, world.Actors.Owner, Bound), Daoris.Kernel.Outcome.Pass, "yes", world.Actors.Owner, Bound);
        await counted;

        await world.Lines.SayAsync(line, "think some more", Level.Ordinary, world.Actors.Owner, Bound);   // the supervisor is asked once for a streak of commitless turns
        await world.Until(line, f => f.OfType<Settled>().Count() == 3, "a third commitless turn, dealt with");
        Assert.Single(world.Facts(line).OfType<Requested>());
        Assert.Equal("lines.waits.nobody", (await World.RowWhere(world.Lines.Rows, r => r.Kind == "line")).WaitsOn!.Words!.Key);   // still said, though not asked again
    }

    [Fact]
    public async Task A_turns_end_is_recorded_first_and_a_failed_submit_is_a_wait_its_timer_retries_a_minute_later()
    {
        using var world = new World();
        world.Delivery.FailNextSubmit = true;
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Waits>().Any(), "the failed submit's wait");

        var facts = world.Facts(line);
        Assert.Single(facts.OfType<TurnEnded>());
        Assert.False(facts.OfType<Submitted>().Any());
        Assert.NotEqual(RowState.Working, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "line")).State);   // the part is idle, the line says so
        world.Clock.Now += TimeSpan.FromSeconds(61);   // only the clock moves: the fault's timer retries it, no look is asked for
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the retried submit");
        Assert.Single(world.Facts(line).OfType<TurnEnded>());   // retried, not re-ended
    }

    [Fact]
    public async Task A_failure_closing_the_quest_is_a_wait_its_timer_retries_a_minute_later_and_the_copy_is_already_returned()
    {
        using var world = new World(max: 1);
        world.Work.FailNextExit = true;
        var quest = await world.Quest("Add b", "stub:build b.txt feature");
        var line = await world.Lines.StartAsync(quest, World.Id, Bound);
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the commit submitted");
        await world.Delivery.LookAsync(Bound);
        await world.Until(line, f => f.OfType<Waits>().Any(), "the close's wait");
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), Bound);   // the copy went back before the close, which keeps no slot
        Assert.NotEqual(RowState.Done, (await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}")).State);

        world.Clock.Now += TimeSpan.FromSeconds(61);   // only the clock moves: the fault's timer closes the quest, no look is asked for
        await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}" && r.State == RowState.Done);
    }

    [Fact]
    public async Task A_stopped_line_that_never_committed_has_no_landing_returns_its_own_copy_and_declines_its_quest_with_the_reason()
    {
        using var world = new World(max: 1);
        var quest = await world.Quest("Never mind", "stub:wait");
        var line = await world.Lines.StartAsync(quest, World.Id, Bound);
        await world.Lines.StopAsync(line, "not wanted any more", world.Actors.Owner, Bound);

        var declined = await World.RowWhere(world.WorkRows("quest"), r => r.Id == $"quest/{quest.Value}" && r.State == RowState.Off);
        Assert.Equal("not wanted any more", declined.Detail!.Authored);
        Assert.Empty(world.Landings());   // no commit, no landing log: stopping one is a no-op for Delivery
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), Bound);   // the session returned its copy
    }

    [Fact]
    public async Task A_session_takes_its_copy_again_after_a_restart_and_returns_it_itself_at_its_exit_with_no_landing_log_to_return_it()
    {
        using var world = new World(max: 1);
        var line = await world.Start("Add w", "stub:wait");
        world.Reopen();
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the part after the restart, on the copy taken again");

        await world.Lines.StopAsync(line, "not wanted any more", world.Actors.Owner, Bound);

        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), Bound);   // the only copy there is was returned, by the session
        Assert.Empty(world.Landings());
    }

    [Fact]
    public async Task A_start_that_failed_after_its_copy_was_taken_is_started_again_on_that_copy_so_a_retry_takes_no_second_slot()
    {
        using var world = new World(max: 1);
        var quest = await world.Quest("Add w", "stub:wait");
        world.Taking.FailNextHead = true;   // the fault between the take and the first fact
        await Assert.ThrowsAsync<IOException>(() => world.Lines.StartAsync(quest, World.Id, Bound));
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));   // a second slot would never come

        var line = await world.Lines.StartAsync(quest, World.Id, bound.Token);

        Assert.Equal(quest.Value, line.Value);
        await world.Lines.StopAsync(line, "not wanted any more", world.Actors.Owner, Bound);
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "next", "main", "test"), bound.Token);   // the one copy was the session's, and went back once
    }

    [Fact]
    public async Task A_stopped_sessions_tidy_reads_the_line_it_recorded_so_a_declaration_since_refused_does_not_hold_it_and_its_watch_ends_with_it()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:wait");
        world.Repo.Commit("daoris.json", """{ "gates": [ { "name": "checks", "run": "node gate.mjs" } ] }""", "the old form");   // main's declaration now refuses

        await world.Lines.StopAsync(line, "not wanted any more", world.Actors.Owner, Bound);

        await world.Until(line, f => f.OfType<Tidied>().Any(), "the tidy, from the line the session recorded");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        await world.Delivery.WatchEnded.WaitAsync(stop.Token);   // a hang is the watch that never ended
    }

    [Fact]
    public async Task A_reds_long_findings_are_capped_on_the_line_and_the_rest_is_in_a_file_the_word_names_and_a_builder_that_commits_nothing_after_it_reaches_the_owner_by_a_deadline()
    {
        using var world = new World(declaration: """{ "checks": [ { "name": "reader", "role": "reader" } ] }""");   // a requirement nobody answers: the run waits on it, so it cannot land before the red
        world.Supervised = true;
        File.WriteAllText(Path.Combine(world.Scratch.Sub("work"), "casting.json"), """{"roles":[],"turnMinutes":5}""");   // a holder's turn is five minutes
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        world.Delivery.Inject(new Red("checks", new string('r', 10_000), world.Facts(line).OfType<Submitted>().Single().Commit));
        await world.Until(line, f => f.OfType<Said>().Any(s => s.By == "delivery"), "the red kept");

        var word = world.Facts(line).OfType<Said>().Single(s => s.By == "delivery").Words;
        Assert.InRange(word.Length, 4_000, 4_500);
        var file = Directory.GetFiles(Path.Combine(world.Scratch.Sub("lines-state"), "sessions"), "*.red-*.txt").Single();
        Assert.Equal((false, true, true), (word.Contains(file), LineState.Of(world.Facts(line).Select(f => (world.Clock.Now, f))).Words.Single(w => w.By == "delivery").Words.Contains(file), File.ReadAllText(file).Length >= 10_000));   // the builder is told the file, no row shows it

        // The run waits on the builder, which ends its turns with no commit: nudged once, then its supervisor is asked, and the line waits for its holder's turn.
        await world.Until(line, f => f.OfType<Requested>().Any(), "the supervisor asked");
        var stall = world.Facts(line).OfType<Requested>().Single();
        var until = stall.Until!.Value;
        var supervisor = world.Actors.Get(world.Bus.Journal().Last(p => p.Kind == "question.asked@1").Actor)!;
        Assert.Equal((ActorKind.Job, "lines", line.Value), (supervisor.Kind, supervisor.Role, supervisor.Session));   // the line's own job asks as its session
        Assert.Null(world.Bus.Request(stall.Request!)!.End);   // the question's request stands open while the holder's turn is out
        var row = await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.Deadline is not null);
        Assert.Equal(("lines.waits.supervisor", (DateTimeOffset?)until, world.Clock.Now.AddMinutes(5)), (row.WaitsOn!.Words!.Key, row.Deadline, until));
        world.Lines.Options.Bus!.Wake("line.due@1", line.Value, world.Clock.Now.AddMinutes(1), world.Actors.Mint(ActorKind.Job, null, new ActorScope("lines")));   // a sooner wake takes the line's one timer
        world.Clock.Now += TimeSpan.FromMinutes(1);
        await world.UntilDue(line, until);   // the look it brings sets the stall's again
        world.Clock.Now = until;
        await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.State == RowState.NeedsYou && r.WaitsOn!.Words!.Key == "lines.waits.stalled");
        await world.Lines.StopAsync(line, "done", world.Actors.Owner, Bound);
        Assert.Equal("withdrawn by its asker", (await world.Work.HeardAsync(world.Questions(line).Single(), Bound)).Words);   // the line's end ended the request
    }

    [Fact]
    public async Task A_word_said_while_a_turn_runs_waits_for_its_end_and_is_delivered_once()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:hold");   // the first turn is held until `release` exists
        await world.Lines.SayAsync(line, "stub:build w.txt hello", Level.Ordinary, world.Actors.Owner, Bound);
        await world.Until(line, _ => world.Turns(line) == "1", "the held turn begun: the stub counts it when its prompt arrives, after the word was said");
        Assert.False(world.Facts(line).OfType<Delivered>().Any());

        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the word's work submitted");

        var facts = world.Facts(line);
        var seen = $"word={facts.OfType<Delivered>().SingleOrDefault()?.Word} turns={world.Turns(line)} said={facts.OfType<Said>().Count()} waits={facts.OfType<Waits>().Any()}";   // each fact named, so a failure says which one differs
        Assert.Equal("word=1 turns=2 said=1 waits=False", seen + (seen == "word=1 turns=2 said=1 waits=False" ? "" : " of " + string.Join(",", facts.Select(f => f.GetType().Name))));   // the word came before the no-commit word would have
    }

    [Fact]
    public async Task A_turns_last_message_is_its_last_whole_one_past_its_bound_in_a_file_only_the_builder_is_told_and_a_turn_that_says_nothing_has_none()
    {
        using var world = new World();
        var line = await world.Start("Talk", "stub:twice first|second");
        await world.Until(line, f => f.OfType<Requested>().Any(), "two commitless turns");
        Assert.Equal("second", world.Facts(line).OfType<TurnEnded>().First().Last.Trim());   // a call between two messages ends the first

        await world.Lines.SayAsync(line, "stub:say " + new string('y', 5_000), Level.Ordinary, world.Actors.Owner, Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Count() == 3, "the long message's turn");
        var turn = world.Facts(line).OfType<TurnEnded>().Last();
        Assert.Equal((4_000, 5_000), (turn.Last.Length, File.ReadAllText(turn.Rest!).Length));
        var output = await World.RowWhere(world.Lines.Rows, r => r.Kind == "output" && r.Title.Authored?.Length > 4_000);
        Assert.Equal((new string('y', 4_000) + "…", true), (output.Title.Authored, Brief.Of(LineState.Of(world.Facts(line).Select(f => (world.Clock.Now, f))), 100_000).Contains(turn.Rest!)));   // no row names the file

        await world.Lines.SayAsync(line, "stub:quiet", Level.Ordinary, world.Actors.Owner, Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Count() == 4, "a turn that says nothing");
        Assert.Equal("", world.Facts(line).OfType<TurnEnded>().Last().Last);   // never the last message of the turn before
    }

    [Fact]
    public async Task A_now_word_of_the_owner_stops_the_turn_first_and_one_of_anyone_else_is_ordinary()
    {
        using var world = new World();
        var line = await world.Start("Add n", "stub:wait");   // the turn runs until it is cancelled
        await world.Lines.SayAsync(line, "a claim", Level.Now, world.Actors.Mint(ActorKind.Agent, null, new ActorScope("helper")), Bound);
        Assert.Equal(Level.Ordinary, world.Facts(line).OfType<Said>().Single().Level);
        Assert.False(world.Facts(line).OfType<PartEnded>().Any());

        await world.Lines.SayAsync(line, "stub:build n.txt now", Level.Now, world.Actors.Owner, Bound);
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the work after the stop submitted");

        var facts = world.Facts(line);
        Assert.Equal(["Cancelled"], facts.OfType<PartEnded>().Select(e => e.How));
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("start", "now"), (parts[0].Why, parts[1].Why));
        Assert.Equal(parts[0].Conversation, parts[1].Conversation);   // the same conversation goes on
        Assert.Equal([1, 2], facts.OfType<Delivered>().Select(d => d.Word));
        Assert.Equal(1, facts.OfType<Said>().Count(s => s.Level == Level.Now));
    }

    [Fact]
    public void Each_trigger_comes_to_one_decision_a_pure_function_of_the_facts()
    {
        var open = new PartOpened(1, "stub", "a", "a-id", "conv", "start");
        LineFact[] ended() => [new TurnEnded(1, "")];

        Assert.IsType<Decision.Hold>(Decider.Decide(Of(open, new Closed("tip")), Trigger.TurnEnded));
        Assert.IsType<Decision.Hold>(Decider.Decide(Of(open, new Stopped("why")), Trigger.WordKept));
        Assert.IsType<Decision.Wait>(Decider.Decide(Of(open, new Said(1, "w", Level.Ordinary, "owner", null)), Trigger.WordKept));   // a turn runs
        Assert.IsType<Decision.Resume>(Decider.Decide(Of([open, .. ended(), new Said(1, "w", Level.Ordinary, "owner", null)]), Trigger.WordKept));
        Assert.IsType<Decision.Interrupt>(Decider.Decide(Of(open, new Said(1, "w", Level.Now, "owner", null)), Trigger.WordKept));
        Assert.IsType<Decision.Resume>(Decider.Decide(Of([open, new Said(1, "w", Level.Ordinary, "owner", null), .. ended()]), Trigger.TurnEnded));   // words go before a nudge
        Assert.IsType<Decision.Wait>(Decider.Decide(Of([open, .. ended(), new Submitted("c")]), Trigger.TurnEnded));   // a commit: the run no longer waits on the build
        Assert.IsType<Decision.Nudge>(Decider.Decide(Of([open, .. ended()]), Trigger.TurnEnded));
        Assert.Equal(new Decision.Ask(), Decider.Decide(Of([open, .. ended(), .. ended()]), Trigger.TurnEnded));
        Assert.IsType<Decision.Wait>(Decider.Decide(Of([open, .. ended(), .. ended(), new Requested("stall"), .. ended()]), Trigger.TurnEnded));   // asked once for the streak
        LineFact[] red(string about) => [new Said(1, "red", Level.Ordinary, "delivery", "red:1", Commit: about), new Sending(1), new Delivered(1), .. ended()];
        Assert.IsType<Decision.Nudge>(Decider.Decide(Of([open, new Submitted("c1"), .. red("c1")]), Trigger.TurnEnded));   // a red said: the run waits on the build again
        Assert.IsType<Decision.Wait>(Decider.Decide(Of([open, new Submitted("c1"), new Submitted("c2"), .. red("c1")]), Trigger.TurnEnded));   // a stale red marks nothing of the next candidate
    }

    [Fact]
    public void A_word_has_two_receipts_a_sending_without_delivered_is_uncertain_shown_and_never_said_again_unasked()
    {
        var open = new PartOpened(1, "stub", "a", "a-id", "conv", "start");
        var said = new Said(1, "w", Level.Ordinary, "owner", null);

        var sent = Of(open, new TurnEnded(1, ""), said, new Sending(1));   // the process ended between Sending and Delivered
        Assert.Empty(sent.Pending);
        Assert.Single(sent.Uncertain);
        Assert.IsNotType<Decision.Resume>(Decider.Decide(sent with { Running = false }, Trigger.TurnEnded));   // the uncertain word is not among what goes
        var row = LineRows.Describe("q", sent with { Running = false }).First();
        Assert.Equal((RowState.NeedsYou, "lines.waits.uncertain"), (row.State, row.WaitsOn!.Words!.Key));
        Assert.Equal("q", row.Subject);   // the key a run and a question about the line name, so the window joins them by it

        Assert.Single(Of(open, said, new Sending(1), new Unsent(1)).Pending);   // saying it failed: held for the next turn's end
        Assert.Empty(Of(open, said, new Sending(1), new Delivered(1)).Uncertain);

        var (live, over) = (LineRows.Describe("q", Of()).First(), LineRows.Describe("q", Of(new Stopped("done with it"))).First());   // a live line states the form it takes words in
        Assert.Equal(("say", "words", true, false), (live.Form!.Send.Verb, live.Form.Field, live.Offers("say") && live.Offers("stop"), live.Acts.Any(a => a.Verb == "say")));   // the send is the form's, the window draws the other acts where it likes
        Assert.Equal((null, false), (over.Form, over.Offers("say")));
    }

    [Fact]
    public void What_is_told_at_one_turn_and_in_a_first_prompt_never_passes_the_limit_and_a_brief_is_bounded_by_weight_cutting_the_oldest_turns_first_and_saying_so()
    {
        WordView Word(int id, int length) => new(id, new string('w', length), Level.Ordinary, "owner", null, Phase.Held);
        var spilled = new List<string>();
        var (text, told) = Brief.Told([Word(1, 20_000), Word(2, 20_000), Word(3, 10)], 28_000, whole => { spilled.Add(whole); return "word.txt"; });
        Assert.Equal([1], told);   // the rest stay held for the next turn's end
        Assert.True(text.Length < Brief.FileAbove);
        var (alone, one) = Brief.Told([Word(1, 100_000)], 28_000, whole => { spilled.Add(whole); return "word.txt"; });
        Assert.Equal([1], one);
        Assert.True(alone.Length < Brief.FileAbove);
        Assert.Contains("word.txt", alone);
        Assert.Equal(100_000, Assert.Single(spilled).Length);

        var started = new Started("r", new string('t', 5_000), new string('b', 100_000), new string('a', 100_000), "base", "c", "p", "stub", "main");
        var state = LineState.Of([(DateTimeOffset.UnixEpoch, (LineFact)started)]);
        var prompt = Brief.Prompt(Brief.Standing("q", started), Brief.Of(state, 40_000), _ => "brief.md");
        Assert.True(prompt.Length < Brief.PromptLimit);
        Assert.Contains("characters left out", Brief.Of(state, 40_000));

        state = Of(new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new TurnEnded(1, "OLDEST " + new string('x', 200)), new TurnEnded(1, "MIDDLE " + new string('x', 200)), new TurnEnded(1, "NEWEST " + new string('x', 200)));
        var whole = Brief.Of(state, 100_000);
        Assert.StartsWith("This brief is not your memory", whole);
        Assert.Contains("The ask, as written:\nA\n", whole);
        Assert.DoesNotContain("left out", whole);
        var bound = Brief.Weight(whole) - 100;
        var cut = Brief.Of(state, bound);
        Assert.True(Brief.Weight(cut) <= bound);
        Assert.DoesNotContain("OLDEST", cut);
        Assert.Contains("NEWEST", cut);
        Assert.Contains("1 earlier turn was left out", cut);

        Assert.Equal(4 * 3 + 1, Brief.Weight("道衍の한a"));   // a Han, kana or Hangul character weighs 3
        var long_ = Brief.Prompt("standing", new string('x', Brief.FileAbove), brief => "brief.md");
        Assert.Contains("brief.md", long_);
        Assert.True(long_.Length < Brief.PromptLimit);
    }

    [Fact]
    public void Every_catalogue_key_the_unit_emits_is_in_both_languages()
    {
        var assembly = typeof(Lines).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        var named = typeof(Lines).Assembly.GetType("Daoris.Lines.LinesWords")!.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(named, catalogue.Keys.Order());
        foreach (var (key, texts) in catalogue)
        {
            Assert.Equal(["en", "zh"], texts.Keys.Order());
            Assert.Contains(texts["zh"], c => c >= 0x4e00 && c <= 0x9fff);
            Assert.False(string.IsNullOrWhiteSpace(texts["en"]), key);
        }
    }
}
