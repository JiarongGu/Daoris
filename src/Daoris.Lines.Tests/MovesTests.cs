using System.Text.Json;
using Daoris.Agents;
using Daoris.Agents.Tests;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>Where a line goes when a part cannot go on (a limit, a hand-over, a restart), and M1 whole: an ask lands, the landing survives a restart.</summary>
[Trait("Category", "Process")]
public class MovesTests
{
    static CancellationToken Bound => World.Bound;

    // A gate that passes; with a marker file named it hangs the first time it runs (the host ends meanwhile) and passes the next.
    const string GateScript = "import fs from 'node:fs'; const marker = process.argv[2]; if (!marker || fs.existsSync(marker)) process.exit(0); "
        + "fs.writeFileSync(marker, 'started'); setInterval(() => {}, 1000);";

    /// <summary>One check of the tree and a reading, seated to `stub-quiet` by the world.</summary>
    static string Declared(string gate) =>
        $$"""{ "checks": [ { "name": "checks", "run": {{JsonSerializer.Serialize(gate)}}, "minutes": 1 }, { "name": "reader", "role": "reader", "minutes": 1 } ] }""";

    static readonly (string, string)[] Repository = [("gate.mjs", GateScript), ("AGENTS.md", "stub:say PASS")];

    static async Task Free(World world)
    {
        // Both copies the repository may hold are free again: the builder's, and the one Prove took.
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "n1", "main", "test"), Bound);
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "n2", "main", "test"), Bound);
    }

    [Fact]
    public async Task M1_an_ask_becomes_a_session_the_stub_builds_the_gate_and_a_declared_reader_pass_in_proves_copy_it_lands_and_both_copies_return()
    {
        using var world = new World(reader: "stub-quiet", declaration: Declared("node gate.mjs"), files: Repository);
        var session = await world.Session("Add b", "stub:build b.txt feature");
        var line = await world.Lines.StartAsync(session, World.Id, Bound);
        var started = world.Facts(line).OfType<Started>().Single();

        await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");
        await world.Delivery.LookAsync(Bound);
        await world.Until(line, f => f.OfType<Closed>().Any() && f.OfType<Tidied>().Any(), "the line closed and tidied");   // Closed is written before the tidy returns the copy and deletes the branches, and a read beside that fails
        await World.RowWhere(world.WorkRows("session"), r => r.Id == $"session/{session.Value}" && r.State == RowState.Done);
        await Free(world);   // both copies are back before the repository is read: what returns them still writes to it, and a read beside that fails

        var answers = world.LandingFacts(line).OfType<Daoris.Delivery.Requested>().Select(r => (r.Requirement, world.Bus.Request(r.Request)!.End!.Outcome)).ToList();
        Assert.Equal([("checks", Outcome.Pass), ("reader", Outcome.Pass)], answers);
        var read = Assert.Single(world.Spy.Started, s => s.Mode == RunMode.Read);
        Assert.Equal("stub-quiet", read.Agent.Value);   // the seat's agent
        Assert.NotEqual(started.CopyPath, read.WorkingDirectory);   // in the copy Prove took, not the builder's
        Assert.Single(world.LandingFacts(line).OfType<Landed>());
        var facts = world.Facts(line);
        Assert.Equal("main", Assert.Single(facts.OfType<LandedOn>()).Line);
        Assert.Single(facts.OfType<Closed>());
        var proof = await world.Copies.IsOnAsync(World.Id, facts.OfType<Submitted>().Single().Commit, "main", Bound);
        Assert.True(proof.Answer == Landing.Landed, proof.How);
        Assert.Equal("feature", File.ReadAllText(Path.Combine(world.Repo.Folder, "b.txt")));
    }

    [Fact]
    public async Task M1_a_host_that_ends_and_starts_again_in_the_middle_of_prove_still_lands_the_run_once_with_one_witness()
    {
        var scratchMarker = Path.Combine(AppContext.BaseDirectory, "marker-" + Guid.NewGuid().ToString("N")[..8]);
        var marker = scratchMarker.Replace('\\', '/');
        using var world = new World(reader: "stub-quiet", declaration: Declared($"node gate.mjs \"{marker}\""), files: Repository);
        try
        {
            var session = await world.Session("Add b", "stub:build b.txt feature");
            var line = await world.Lines.StartAsync(session, World.Id, Bound);
            await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit submitted");

            var looking = world.Delivery.LookAsync(Bound);
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (!File.Exists(scratchMarker)) await Task.Delay(25, wait.Token);   // the gate is running in Prove's copy
            world.Delivery.Dispose();   // the host ends: the act it carried ends with it
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => looking);
            world.Reopen();

            await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the builder's part resumed");
            await world.Delivery.LookAsync(Bound);   // what was asked is closed as broken; it is asked again after the minute
            world.Clock.Now += TimeSpan.FromMinutes(1);
            await world.Delivery.LookAsync(Bound);
            await world.Until(line, f => f.OfType<Closed>().Any(), "the line closed");   // the line writes it after the session's close
            await World.RowWhere(world.WorkRows("session"), r => r.Id == $"session/{session.Value}" && r.State == RowState.Done);

            var answers = world.LandingFacts(line).OfType<Daoris.Delivery.Requested>().Select(r => (r.Requirement, world.Bus.Request(r.Request)!.End!.Outcome)).ToList();
            Assert.Equal([("checks", Outcome.Broken), ("checks", Outcome.Pass), ("reader", Outcome.Pass)], answers);
            var landed = Assert.Single(world.LandingFacts(line).OfType<Landed>());
            var facts = world.Facts(line);
            Assert.Equal(landed.Witness, Assert.Single(facts.OfType<LandedOn>()).Tip);
            Assert.Single(facts.OfType<Closed>());
            Assert.Equal("feature", File.ReadAllText(Path.Combine(world.Repo.Folder, "b.txt")));
            await Free(world);
        }
        finally { if (File.Exists(scratchMarker)) File.Delete(scratchMarker); }
    }

    [Fact]
    public async Task A_part_that_ends_limited_opens_the_next_on_another_account_of_the_same_agent_briefed_with_the_ask_the_last_message_and_the_red()
    {
        using var world = new World(second: true);
        world.Accounts.Record(world.B!, new Daoris.Agents.Used(world.Clock.Now, [new WindowUse("five_hour", 0.5, null)]));   // a has the room: the line starts there
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Requested>().Any(), "two commitless turns");
        world.Delivery.Inject(new Red("checks", "b.txt is wrong."));
        await world.Until(line, f => f.OfType<TurnEnded>().Count() == 3, "the red's turn");
        await world.Lines.SayAsync(line, "stub:limit", Level.Ordinary, world.Actors.Root, Bound);   // this turn ends limited
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the next part's first turn");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("start", "limit"), (parts[0].Why, parts[1].Why));
        Assert.Equal(parts[0].Agent, parts[1].Agent);
        Assert.NotEqual(parts[0].AccountId, parts[1].AccountId);
        Assert.Equal(("a", "b"), (parts[0].Account, parts[1].Account));
        Assert.Equal(["Limit"], facts.OfType<PartEnded>().Select(e => e.How));
        Assert.NotEqual(parts[0].Conversation, parts[1].Conversation);   // an account's conversation does not cross to another
        Assert.Equal([1, 2, 3], facts.OfType<Delivered>().Select(d => d.Word));   // the word the limit ended on is not said again

        var brief = facts.OfType<TurnEnded>().Single(t => t.Part == 2).Last;   // the stub echoes the first prompt
        foreach (var told in new[] { "not your memory", "Add a file.", "Only think about it.", "checks is red: b.txt is wrong.", "answer 3" })
            Assert.Contains(told, brief);
        Assert.True(Brief.Weight(brief) < 40_000);
        Assert.Equal(RowState.Idle, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "part" && r.Id.EndsWith("/2", StringComparison.Ordinal))).State);   // open, between turns
    }

    [Fact]
    public async Task A_restart_in_the_middle_of_a_turn_resumes_the_same_conversation_on_its_account_with_a_restart_word_and_the_held_words_survive()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:hold");   // the first turn is held; `release` never exists
        await world.Lines.SayAsync(line, "remember the second file", Level.Ordinary, world.Actors.Root, Bound);
        Assert.Empty(world.Facts(line).OfType<Delivered>());

        world.Reopen();
        // The turn's end and the word's delivery are written by two tasks, in either order: the test waits for both.
        await world.Until(line, f => f.OfType<TurnEnded>().Any() && f.OfType<Delivered>().Any(d => d.Word == 1), "the resumed turn's end and the held word's delivery");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(("start", "restart"), (parts[0].Why, parts[1].Why));
        Assert.Equal((parts[0].Conversation, parts[0].AccountId), (parts[1].Conversation, parts[1].AccountId));
        Assert.Equal(["Lost"], facts.OfType<PartEnded>().Select(e => e.How));   // the old part ended before the new opened
        Assert.InRange(int.Parse(world.Turns(line)), 2, 3);   // the same conversation took a second turn (and perhaps the nudge after it)
        var told = facts.OfType<TurnEnded>().First().Last;
        Assert.Contains(Line.RestartWords, told);
        Assert.Contains("remember the second file", told);
        Assert.DoesNotContain("not your memory", told);   // resumed, not briefed
        Assert.Single(facts.OfType<Delivered>(), d => d.Word == 1);   // once
    }

    [Fact]
    public async Task A_line_whose_start_crashed_before_its_first_part_opened_is_found_on_reopen_and_its_builder_is_opened_then()
    {
        using var world = new World();
        var session = await world.Session("Add b", "stub:build b.txt feature");
        var copy = await world.Copies.TakeAsync(new CopyRequest(World.Id, session.Value, "main", session.Value), Bound);   // the session's own copy, as its start takes it
        new Daoris.Kernel.FactLog<LineFact>(Path.Combine(world.Scratch.Sub("lines-state"), "sessions"), session.Value, world.Clock).Append(new Started(World.Id.Value,            await world.Copies.HeadOfAsync(copy, Bound), copy.Id, copy.Path, "stub", "main"));

        world.Reopen();
        var line = new SessionId(session.Value);
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the builder's commit");

        var facts = world.Facts(line);
        Assert.Equal("start", Assert.Single(facts.OfType<PartOpened>()).Why);
        await world.Delivery.LookAsync(Bound);
        await World.RowWhere(world.WorkRows("session"), r => r.Id == $"session/{session.Value}" && r.State == RowState.Done);
    }

    /// <summary>Until the line's next part waits for the scheduler: why, and until when.</summary>
    static async Task<(Words Why, DateTimeOffset Until)> Admitting(World world, SessionId line)
    {
        var changed = new SemaphoreSlim(0);   // never disposed: a change told as the wait ends must find it
        void Told() => changed.Release();
        world.Scheduler.Changed += Told;
        try
        {
            (Words Why, DateTimeOffset Until)? wait;
            while ((wait = world.Scheduler.Wait(Daoris.Kernel.Ask.Session, line.Value)) is null) await changed.WaitAsync(Bound);
            return wait.Value;
        }
        finally { world.Scheduler.Changed -= Told; }
    }

    [Fact]
    public async Task A_resume_the_agent_refuses_goes_on_as_a_briefed_new_part_on_a_ready_account_with_the_words_it_could_not_take()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:hold");
        await world.Lines.SayAsync(line, "remember the second file", Level.Ordinary, world.Actors.Root, Bound);
        var first = world.Facts(line).OfType<PartOpened>().Single();
        File.Delete(Path.Combine(world.StubHome, "conversations", first.Conversation));   // a conversation the agent no longer has: its resume is refused
        world.Reopen();
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");   // the briefed part is told the session's brief too, which holds the turn until this exists
        var wait = await Admitting(world, line);   // the refused resume put the one account in its back-off: the briefed part waits until it is ready again
        Assert.Equal(MachineWords.WaitsMaker, wait.Why.Key);
        world.Clock.Now = wait.Until;
        world.Scheduler.Look();
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "a turn after the refused resume");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(["start", "restart", "retry"], parts.Select(p => p.Why));
        Assert.Single(parts.Select(p => p.AccountId).Distinct());   // the same account, ready again
        Assert.NotEqual(first.Conversation, parts[2].Conversation);
        Assert.DoesNotContain(facts.OfType<Waits>(), w => w.Why.StartsWith("fault", StringComparison.Ordinal));
        // The briefed part's first turn. A nudge may end a second turn before the facts are read; any turn beyond the first is a nudge's.
        var ends = facts.OfType<TurnEnded>().ToList();
        Assert.InRange(ends.Count, 1, 1 + facts.OfType<Said>().Count(s => s.Words == Line.NudgeWords));
        var told = ends[0].Last;
        Assert.Contains("not your memory", told);
        Assert.Contains("remember the second file", told);
    }

    [Fact]
    public async Task A_stopped_turn_whose_conversation_is_gone_reopens_briefed_on_a_ready_account_while_its_own_is_limited()
    {
        using var world = new World(second: true);
        world.Accounts.Record(world.B!, new Daoris.Agents.Used(world.Clock.Now, [new WindowUse("five_hour", 0.5, null)]));   // a has the room: the line starts there
        var line = await world.Start("Add w", "stub:hold");
        var first = world.Facts(line).OfType<PartOpened>().Single();
        Assert.Null((await world.Lines.Rows.PressAsync(new Press($"line/{line.Value}", "stop-turn", null), Bound)).Refusal);
        File.Delete(Path.Combine(world.StubHome, "conversations", first.Conversation));   // its resume is refused
        world.Accounts.Record(world.A, new Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));
        File.WriteAllText(Path.Combine(world.Scratch.Sub("stub-home-b"), "release"), "");   // the briefed part is told the session's brief too, which holds the turn until this exists
        await world.Lines.SayAsync(line, "go on", Level.Ordinary, world.Actors.Root, Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "a turn after the refused resume");

        var parts = world.Facts(line).OfType<PartOpened>().ToList();
        Assert.Equal(["start", "now", "retry"], parts.Select(p => p.Why));
        Assert.Equal((world.A.Value, world.A.Value, world.B!.Value), (parts[0].AccountId, parts[1].AccountId, parts[2].AccountId));   // the resume on its own account, the briefed part where one is ready
    }

    [Fact]
    public async Task A_part_that_cannot_be_opened_is_a_wait_with_its_reason_tried_again_by_its_timer_after_1_4_and_16_minutes_and_the_supervisor_is_asked_once()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:hold");
        world.Flaky.Fail = 3;   // the restart's resume fails, and the next two tries
        world.Reopen();
        await world.Until(line, f => f.OfType<MoveFailed>().Any(), "the first failure");

        var row = await World.RowWhere(world.Lines.Rows, r => r.Kind == "line");
        Assert.Equal((RowState.Waiting, "lines.waits.retry"), (row.State, row.WaitsOn!.Words!.Key));
        async Task Failures(TimeSpan backoff, int count)   // only the clock moves: the bus's timer tries again, no look is asked for
        {
            await world.UntilDue(line, world.Clock.Now + backoff);   // counted from the last failure, not before
            world.Clock.Now += backoff;
            await world.Until(line, f => f.OfType<MoveFailed>().Count() == count, $"{count} failures");
        }
        await Failures(TimeSpan.FromMinutes(1), 2);
        await Failures(TimeSpan.FromMinutes(4), 3);
        Assert.Empty(world.Facts(line).OfType<Requested>());
        await world.UntilDue(line, world.Clock.Now + TimeSpan.FromMinutes(16));
        world.Clock.Now += TimeSpan.FromMinutes(16);
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the part opened at last");

        Assert.Single(world.Facts(line).OfType<Requested>(), r => r.Topic == "place");
        Assert.Equal("restart", world.Facts(line).OfType<PartOpened>().Last().Why);
    }

    [Fact]
    public async Task A_line_at_its_limit_with_no_ready_account_parks_until_the_reset_and_its_timer_goes_on_in_the_conversation_then()
    {
        using var world = new World();
        var line = await world.Start("Think", "stub:limit");   // the first turn ends at the only account's limit
        await world.Until(line, f => f.OfType<Waits>().Any(w => w.Why == Line.PlaceWait), "the wait for a place");
        var reset = world.Accounts.Of(TestAgents.Stub).Single().LimitedUntil!.Value;

        await world.UntilDue(line, reset);   // nothing sooner: no recheck polls the accounts
        world.Clock.Now = reset;
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the part at the reset");

        var parts = world.Facts(line).OfType<PartOpened>().ToList();
        Assert.Equal(("limit", parts[0].Conversation), (parts[1].Why, parts[1].Conversation));
    }

    [Fact]
    public async Task A_hand_over_to_an_agent_with_no_ready_account_waits_the_words_still_go_to_the_current_part_and_an_account_that_becomes_ready_hands_it_over()
    {
        using var world = new World();
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Requested>().Any(), "two commitless turns");
        world.Accounts.Switch(world.A, false);
        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, world.Actors.Root, Bound);   // no account of it is ready
        await world.Lines.SayAsync(line, "stub:say hello", Level.Ordinary, world.Actors.Root, Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Count() == 3, "the word's turn");

        Assert.Equal([1, 2], world.Facts(line).OfType<Delivered>().Select(d => d.Word));
        Assert.Single(world.Facts(line).OfType<PartOpened>());
        world.Accounts.Switch(world.A, true);   // the change wakes the line: neither the clock nor a look moves
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the hand-over");
        Assert.Equal(("stub-quiet", "agent"), (world.Facts(line).OfType<PartOpened>().Last().Agent, world.Facts(line).OfType<PartOpened>().Last().Why));
    }

    [Fact]
    public async Task A_hand_over_asked_while_a_turn_runs_is_honoured_when_a_limit_ends_that_turn()
    {
        using var world = new World(second: true);
        world.Accounts.Record(world.B!, new Daoris.Agents.Used(world.Clock.Now, [new WindowUse("five_hour", 0.5, null)]));
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Requested>().Any(), "two commitless turns");
        await world.Lines.SayAsync(line, "stub:hold stub:limit", Level.Ordinary, world.Actors.Root, Bound);   // a turn that ends limited, once released
        await world.Until(line, f => f.OfType<Delivered>().Count() == 2, "the turn running");
        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, world.Actors.Root, Bound);
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the next part");

        var next = world.Facts(line).OfType<PartOpened>().Last();
        Assert.Equal(("stub-quiet", "agent", "b"), (next.Agent, next.Why, next.Account));
    }

    [Fact]
    public async Task A_hand_over_leaves_a_picked_account_only_for_a_caller_holding_operate()
    {
        using var world = new World(second: true);
        world.Pick = world.A;
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        var helper = world.Actors.Mint(ActorKind.Agent, null, new ActorScope("helper"));

        var refused = await Assert.ThrowsAsync<LineRefusedException>(() => world.Lines.HandOverAsync(line, TestAgents.StubQuiet, helper, Bound));
        Assert.Equal(("permission", "no permission for operate"), (refused.Reason, refused.Message));
        await world.Work.Access.SetAsync(new Daoris.Access.Rule("helper", Acts.Operate, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Root, Bound);
        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, helper, Bound);
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the hand-over of a caller holding operate");
    }

    [Fact]
    public async Task A_turns_end_is_settled_its_head_read_and_submitted_before_a_hand_over_opens_the_next_part()
    {
        using var world = new World();
        world.Delivery.FailNextSubmit = true;
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Waits>().Any(), "the failed submit");
        Assert.Empty(world.Facts(line).OfType<Submitted>());

        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, world.Actors.Root, Bound);
        var facts = world.Facts(line).ToList();
        Assert.InRange(facts.FindIndex(f => f is Submitted), 0, facts.FindIndex(f => f is PartOpened { Part: 2 }) - 1);
    }

    [Fact]
    public async Task A_word_a_crash_left_between_sending_and_delivered_shows_as_uncertain_on_reopen_and_is_not_sent_again()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:hold");
        await world.Lines.SayAsync(line, "first", Level.Ordinary, world.Actors.Root, Bound);
        var log = new Daoris.Kernel.FactLog<LineFact>(Path.Combine(world.Scratch.Sub("lines-state"), "sessions"), line.Value, world.Clock);
        log.Append(new Said(2, "half sent", Level.Ordinary, "root", null));   // the crash fell between the two receipts
        log.Append(new Sending(2));

        world.Reopen();
        await world.Until(line, f => f.OfType<Requested>().Any(), "the turns after the restart");

        var facts = world.Facts(line);
        Assert.DoesNotContain(facts.OfType<TurnEnded>(), t => t.Last.Contains("half sent", StringComparison.Ordinal));
        Assert.Equal(1, facts.OfType<Delivered>().Count(d => d.Word == 1));
        Assert.DoesNotContain(facts.OfType<Delivered>(), d => d.Word == 2);
        var row = await World.RowWhere(world.Lines.Rows, r => r.Kind == "line" && r.State == RowState.NeedsYou);
        Assert.Equal(("lines.waits.uncertain", "1"), (row.WaitsOn!.Words!.Key, row.WaitsOn.Words.Args!["count"]));
    }

    [Fact]
    public async Task A_hand_over_opens_the_next_part_on_the_named_agent_in_the_same_copy_at_the_turns_end_and_is_refused_for_the_same_agent_and_account_and_a_stopped_line()
    {
        using var world = new World();
        var line = await world.Start("Think", "Only think about it.");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        Assert.Equal("same", (await Assert.ThrowsAsync<LineRefusedException>(() => world.Lines.HandOverAsync(line, TestAgents.Stub, world.Actors.Root, Bound))).Reason);   // it already is on that agent and account

        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, world.Actors.Root, Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the next part's first turn");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal((("stub", "start"), ("stub-quiet", "agent")), ((parts[0].Agent, parts[0].Why), (parts[1].Agent, parts[1].Why)));
        Assert.Single(facts.OfType<PartEnded>());   // the old part ended first
        Assert.Contains("not your memory", facts.OfType<TurnEnded>().Single(t => t.Part == 2).Last);
        Assert.Equal(world.Spy.Started[0].WorkingDirectory, world.Spy.Started[1].WorkingDirectory);   // the same copy
        var makers = facts.OfType<PartOpened>().Select(p => world.Actors.Get(p.Actor!)!).ToList();   // each part's actor, its agent
        Assert.Equal(["stub", "stub-quiet"], makers.Select(m => m.Agent));
        Assert.Equal([line.Value], makers.Select(m => m.Session).Distinct());   // a hand-over is minted with the session id, so the part handed over to cannot check the work either

        await world.Lines.StopAsync(line, "enough", world.Actors.Root, Bound);
        Assert.Equal("stopped", (await Assert.ThrowsAsync<LineRefusedException>(() => world.Lines.HandOverAsync(line, TestAgents.Stub, world.Actors.Root, Bound))).Reason);
    }

    [Fact]
    public void A_limit_goes_to_another_ready_account_then_the_roles_next_agent_then_waits_for_the_earliest_reset_and_never_leaves_a_picked_account()
    {
        var now = DateTimeOffset.UnixEpoch;
        var started = new Started("r", "base", "c", "p", "stub", "main");
        LineState Of(params LineFact[] facts) => LineState.Of(facts.Select(f => (now, f)).Prepend((now, (LineFact)started)));
        var limited = Of(new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new PartEnded(1, "Limit"));
        AccountReading Ready(string id) => new(new AccountId(id), true, null);
        AccountReading Cool(string id, int hours) => new(new AccountId(id), false, now.AddHours(hours));
        var current = new AccountId("a-id");
        Candidate Next(params AccountReading[] accounts) => new(new AgentId("other"), accounts);
        Decision Place(AccountId? picked, AccountReading[] same, params Candidate[] next) =>
            Decider.Decide(limited, Trigger.Place, new Reach(current, picked, same, next, []));

        Assert.Equal(new Decision.Move(new AgentId("stub"), new AccountId("b"), "limit"), Place(null, [Cool("a-id", 5), Ready("b")], Next(Ready("c"))));
        Assert.Equal(new Decision.Move(new AgentId("other"), new AccountId("c"), "agent"), Place(null, [Cool("a-id", 5), Cool("b", 3)], Next(Cool("x", 1), Ready("c"))));
        Assert.Equal(new Decision.Park(now.AddHours(1)), Place(null, [Cool("a-id", 5), Cool("b", 3)], Next(Cool("c", 1))));   // the earliest, computed
        Assert.Equal(new Decision.Park(now.AddHours(5)), Place(new AccountId("a-id"), [Cool("a-id", 5), Ready("b")], Next(Ready("c"))));   // root's pick: its own reset
        Assert.Equal(new Decision.Move(new AgentId("stub"), new AccountId("a-id"), "limit"), Place(new AccountId("a-id"), [Ready("a-id"), Ready("b")]));   // and back to it when it is ready
        Assert.IsType<Decision.Hold>(Place(null, []));

        var handing = Of(new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new Handing("other"), new TurnEnded(1, ""));
        Assert.Equal(new Decision.Move(new AgentId("other"), new AccountId("c"), "agent"),
            Decider.Decide(handing, Trigger.TurnEnded, new Reach(current, null, [], [], [Cool("x", 1), Ready("c")])));
        Assert.IsType<Decision.Wait>(Decider.Decide(handing with { Running = true }, Trigger.TurnEnded, new Reach(current, null, [], [], [Ready("c")])));   // a turn runs
    }

    [Fact]
    public void A_brief_whose_ask_and_session_are_in_han_characters_still_fits_the_bound_by_weight_and_says_what_it_cut()
    {
        var started = new Started("r", "base", "c", "p", "stub", "main");
        var state = LineState.Of([(DateTimeOffset.UnixEpoch, (LineFact)started)]);
        var brief = Brief.Of(state, new SessionWords("T", new string('简', 8_000), new string('问', 8_000)), 10_000);
        Assert.True(Brief.Weight(brief) <= 10_000);
        Assert.Contains("characters left out", brief);
    }
}
