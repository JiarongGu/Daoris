using System.Text.Json;
using Daoris.Drivers.Tests;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>A session pinned and caught up, on the SessionManager side: the presses that stop, finish and say, the queued words, what each part does now, the limit wait and the story's classes.</summary>
public class SessionActsTests
{
    static readonly Started Begun = new("r", "base", "c", "p", "stub", "main");
    static readonly PartOpened Open = new(1, "stub", "a", "a-id", "conv", "start");

    static SessionState Of(params SessionFact[] facts) => SessionState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (SessionFact)Begun)));

    static CancellationToken Bound => World.Bound;

    [Fact]
    public async Task A_part_the_machine_has_no_room_for_says_so_on_the_sessions_row_and_opens_when_a_release_grants_it()
    {
        using var world = new World();
        var busy = await world.Busy();
        var session = await world.Start("Held", "stub:say done");   // the start returns: the session never awaits the machine
        var row = await world.Waiting(session);
        Assert.Equal((RowState.Waiting, world.Clock.Now + TimeSpan.FromMinutes(30)), (row.State, row.Deadline));   // its turn, from its ask
        Assert.Empty(world.Facts(session).OfType<PartOpened>());

        await busy.DisposeAsync();
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the part's first turn");
        Assert.Single(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public async Task A_stop_while_the_part_waits_for_the_machine_withdraws_its_ask_and_stops_the_session()
    {
        using var world = new World();
        var busy = await world.Busy();
        var session = await world.Start("Held", "stub:say done");
        await world.Waiting(session);

        await world.SessionManager.StopAsync(session, "stopped by root", world.Actors.Root, Bound);
        Assert.Null(world.Scheduler.Wait(Daoris.Kernel.AdmissionRequest.Session, session.Value));
        await busy.DisposeAsync();
        await World.RowWhere(world.WorkRows("ask"), r => r.State == RowState.Done);   // declined by the stop, not given up by a start
        Assert.Empty(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public async Task A_finish_while_the_first_part_waits_for_the_machine_withdraws_its_ask_and_finishes_the_session_with_nothing_to_land()
    {
        using var world = new World();
        var busy = await world.Busy();
        var session = await world.Start("Held", "stub:say done");
        await world.Waiting(session);

        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.Acts.Any(a => a.Verb == "finish"));
        Assert.Null((await world.SessionManager.Rows.PressAsync(new Press(row.Id, "finish", null, row.Version, world.Actors.Root), Bound)).Refusal);
        Assert.Null(world.Scheduler.Wait(Daoris.Kernel.AdmissionRequest.Session, session.Value));
        await busy.DisposeAsync();
        await World.RowWhere(world.WorkRows("ask"), r => r.State == RowState.Done);
        Assert.Empty(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public async Task A_hand_over_while_the_part_waits_for_the_machine_opens_on_the_named_agent_when_the_machine_admits_it()
    {
        using var world = new World();
        world.SignInSecond();
        var session = await world.Start("Held", "stub:wait");
        Assert.Null((await world.SessionManager.Rows.PressAsync(new Press($"line/{session.Value}", "stop-turn", null), Bound)).Refusal);
        var busy = await world.Busy();
        await world.SessionManager.SayAsync(session, "go on", Level.Ordinary, world.Actors.Root, Bound);
        await world.Waiting(session);

        await world.SessionManager.HandOverAsync(session, TestAgents.StubSecond, world.Actors.Root, Bound);   // the stub's ask is withdrawn, the second stub's waits in its stead
        await busy.DisposeAsync();
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part on the named agent");
        Assert.Equal(["stub", TestAgents.StubSecond.Value], world.Facts(session).OfType<PartOpened>().Select(p => p.Agent));
    }

    [Fact]
    public async Task A_hand_over_while_the_first_part_waits_for_the_machine_opens_on_the_named_agent_once_the_machine_is_free()
    {
        using var world = new World();
        world.SignInSecond();
        var busy = await world.Busy();
        var session = await world.Start("Held", "stub:say done");
        await world.Waiting(session);

        await world.SessionManager.HandOverAsync(session, TestAgents.StubSecond, world.Actors.Root, Bound);   // no account changes after: the session asks for the named agent itself
        await busy.DisposeAsync();
        await world.Until(session, f => f.OfType<PartOpened>().Any(), "the first part");
        Assert.Equal([TestAgents.StubSecond.Value], world.Facts(session).OfType<PartOpened>().Select(p => p.Agent));
    }

    [Fact]
    public async Task A_hand_over_of_a_sessions_idle_part_on_a_short_machine_is_admitted_at_once()
    {
        using var world = new World();
        world.SignInSecond();
        var session = await world.Start("Idle", "stub:say done");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the first turn");
        world.Machine.Memory = 1;   // nothing of Daoris's held but the session's own part

        await world.SessionManager.HandOverAsync(session, TestAgents.StubSecond, world.Actors.Root, Bound);
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part on the named agent");   // admitted: the move parks the idle part first, so none of the session's holds a place
    }

    [Fact]
    public async Task A_granted_part_whose_start_fails_shows_the_retry_wait_not_the_machines()
    {
        using var world = new World();
        var busy = await world.Busy();
        var session = await world.Start("Held", "stub:say done");
        await world.Waiting(session);

        world.Flaky.Fail = 1;
        await busy.DisposeAsync();
        await world.Until(session, f => f.OfType<MoveFailed>().Any(), "the failed start");
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.WaitsOn?.Words?.Key == SessionManagerWords.WaitsRetry);
    }

    [Fact]
    public async Task A_session_whose_move_waits_for_an_accounts_reset_after_its_ask_queued_holds_no_place_and_no_ask()
    {
        using var world = new World(second: true);
        world.Accounts.Record(world.B!, new Daoris.Drivers.Used(world.Clock.Now, [new(TimeSpan.FromHours(5), 0.5, null)], Daoris.Drivers.UsageSource.Cli));   // a has the room: the session starts there
        var session = await world.Start("Limited", "stub:say done");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the first turn");
        var busy = await world.Busy();
        await world.SessionManager.SayAsync(session, "stub:limit", Level.Ordinary, world.Actors.Root, Bound);   // its account at its limit: the session moves to b, whose start waits for the machine
        await world.Waiting(session);

        world.Accounts.Record(world.B!, new Daoris.Drivers.Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));   // b at its limit too: the session waits for the reset
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.State == RowState.Waiting && r.WaitsOn?.Words?.Key != MachineWords.WaitsMemory);
        await busy.DisposeAsync();
        Assert.NotNull(world.Scheduler.Queue(new Daoris.Kernel.AdmissionRequest(Daoris.Kernel.AdmissionRequest.Session, "next", "builder/stub", TimeSpan.FromMinutes(30)) { Repo = "r" }).Lease);   // nothing of sessions held: admitted on the short reading
        Assert.Null(world.Scheduler.Wait(Daoris.Kernel.AdmissionRequest.Session, session.Value));
    }

    [Fact]
    public async Task A_parked_sessions_reopen_that_waits_for_the_machine_gives_up_its_ask_when_every_account_turns_limited_and_waits_for_the_reset()
    {
        using var world = new World(second: true);
        world.Accounts.Record(world.B!, new Daoris.Drivers.Used(world.Clock.Now, [new(TimeSpan.FromHours(5), 0.5, null)], Daoris.Drivers.UsageSource.Cli));   // a has the room
        var session = await world.Start("Parked", "stub:say done");
        await world.Until(session, f => f.OfType<PartEnded>().Any(e => e.How == "Parked"), "the idle part parked");   // a word now wakes a parked session: its reopen asks for a place
        var busy = await world.Busy();
        await world.SessionManager.SayAsync(session, "go on", Level.Ordinary, world.Actors.Root, Bound);
        await world.Waiting(session);

        world.Accounts.Record(world.A, new Daoris.Drivers.Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));   // every account of the agent at its limit while the ask queued
        world.Accounts.Record(world.B!, new Daoris.Drivers.Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.State == RowState.Waiting && r.WaitsOn?.Words?.Key != MachineWords.WaitsMemory);
        await busy.DisposeAsync();
        Assert.Null(world.Scheduler.Wait(Daoris.Kernel.AdmissionRequest.Session, session.Value));
    }

    [Fact]
    public void A_live_session_offers_stop_finish_and_stop_the_turn_as_separate_presses_and_its_form_sends_at_the_end_of_the_turn_or_now()
    {
        var live = SessionRows.Describe("q", "T", Of(Open)).First();
        var idle = SessionRows.Describe("q", "T", Of(Open, new TurnEnded(1, "done"), new Finishing(1, "root-actor"))).First();
        var over = SessionRows.Describe("q", "T", Of(Open, new Stopped("x"))).First();

        Assert.All(new[] { "stop", "finish", "stop-turn", "say", "say-now" }, verb => Assert.True(live.Offers(verb)));
        Assert.Equal([false, false, true], new[] { "finish", "stop-turn", "stop" }.Select(v => live.Acts.Single(a => a.Verb == v).Confirm));   // only stopping the whole session is held to confirm
        Assert.Equal(("say", "say-now"), (live.Form!.Send.Verb, live.Form.Urgent!.Verb));
        Assert.All([.. live.Acts, live.Form.Send, live.Form.Urgent], a => Assert.Equal(a.Label.Key + ".tip", a.Tip!.Key));   // each press is a short word, and the sentence that says what it does is its tip
        Assert.False(idle.Offers("stop-turn") || idle.Offers("finish"));   // no turn runs to stop, and the finish is held already
        Assert.Empty(over.Acts);
    }

    [Fact]
    public void Only_roots_own_held_words_are_queued_to_send_now_remove_or_edit()
    {
        var said = new Said(1, "later", Level.Ordinary, "root", null);
        SessionFact[] others = [new Said(2, "checks is red", Level.Ordinary, "delivery", "answered:1"), new Said(3, Session.NudgeWords, Level.Ordinary, "lines", null), new Finishing(4, "root-actor"), new Said(5, "now", Level.Now, "root", null)];

        var rows = SessionRows.Describe("q", "T", Of([Open, said, .. others])).ToList();
        var word = Assert.Single(rows, r => r.Kind == "word");

        Assert.Equal(("word/q/1", "q", Shape.Form, "later", "lines.word.queued"), (word.Id, word.Subject, word.Shape, word.Form!.Initial, word.Detail!.Words!.Key));
        Assert.Equal(["send-now", "remove"], word.Acts.Select(a => a.Verb));
        Assert.Equal("edit", word.Form.Send.Verb);
        Assert.DoesNotContain("word/q/1", rows[0].Children);   // the parts are the session's children, the queue stands beside them
        Assert.Equal("lines.word.next-word", SessionRows.Describe("q", "T", Of(Open, new TurnStopped(1, "root-actor"), new PartEnded(1, "Cancelled"), said)).Single(r => r.Kind == "word").Detail!.Words!.Key);
        Assert.Equal("better", Of(Open, said, new Reworded(1, "better")).Queued.Single().Words);
        Assert.DoesNotContain(SessionRows.Describe("q", "T", Of(Open, said, new Withdrawn(1))), r => r.Kind == "word");
        Assert.DoesNotContain(SessionRows.Describe("q", "T", Of(Open, said, new Hastened(1))), r => r.Kind == "word");   // a word sent now is in flight
    }

    [Fact]
    public void A_part_is_titled_in_words_by_its_agent_and_its_start_never_by_its_agents_id()
    {
        var title = SessionRows.Describe("q", "T", Of(Open)).Single(r => r.Kind == "part").Title;
        Assert.Null(title.Authored);
        Assert.Equal(("lines.part.name", "1"), (title.Words!.Key, title.Words.Args!["part"]));
    }

    [Fact]
    public void A_replied_ask_no_longer_holds_the_session_or_its_part_on_roots_permission()
    {
        var asked = Of(Open, new Requested("grant", "question/1"));
        Assert.Equal("lines.part.permission", SessionRows.Describe("q", "T", asked).Single(r => r.Kind == "part").WaitsOn!.Words!.Key);
        Assert.Equal(RowState.NeedsYou, SessionRows.Describe("q", "T", asked).Single(r => r.Kind == "line").State);

        var replied = Of(Open, new Requested("grant", "question/1"), new Replied("question/1", Outcome.Pass));
        Assert.NotEqual("lines.part.permission", SessionRows.Describe("q", "T", replied).Single(r => r.Kind == "part").WaitsOn!.Words!.Key);
        Assert.NotEqual(RowState.NeedsYou, SessionRows.Describe("q", "T", replied).Single(r => r.Kind == "line").State);
    }

    [Fact]
    public void A_part_says_what_it_does_now_offers_stop_while_it_runs_and_its_output_is_its_last_message_of_a_turn()
    {
        var running = SessionRows.Describe("q", "T", Of(Open)).ToList();
        var asking = SessionRows.Describe("q", "T", Of(Open, new Requested("grant", "question/1"))).Single(r => r.Kind == "part");
        var ended = SessionRows.Describe("q", "T", Of(Open, new TurnEnded(1, "all done"), new PartEnded(1, "Done"))).ToList();

        var part = running.Single(r => r.Kind == "part");
        Assert.Equal(("lines.part.thinking", "stop-turn"), (part.WaitsOn!.Words!.Key, part.Acts.Single().Verb));
        Assert.Equal("lines.part.permission", asking.WaitsOn!.Words!.Key);
        Assert.Equal("lines.part.silent", running.Single(r => r.Shape == Shape.Well).Title.Words!.Key);
        var done = ended.Single(r => r.Kind == "part");
        Assert.Empty(done.Acts);
        Assert.Equal("all done", ended.Single(r => r.Shape == Shape.Well).Title.Authored);
        Assert.Contains(ended.Single(r => r.Shape == Shape.Well).Id, done.Children);
    }

    [Fact]
    public void A_session_at_a_limit_says_when_it_goes_on_and_on_which_account_and_offers_the_account_that_is_ready()
    {
        var at = new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
        var state = Of(Open, new PartEnded(1, "Limit"), new Waits(Session.PlaceWait));

        var row = SessionRows.Describe("q", "T", state, new LimitView("work", at, "spare")).First();
        var plain = SessionRows.Describe("q", "T", state, new LimitView("work", null, null)).First();
        var lost = SessionRows.Describe("q", "T", Of(Open, new PartEnded(1, "Lost"), new Waits(Session.PlaceWait)), new LimitView("work", at, "spare")).First();

        Assert.Equal(("lines.waits.limit", "work", at), (row.WaitsOn!.Words!.Key, row.WaitsOn.Words.Args!["account"], row.Deadline));   // the instant is the row's deadline, drawn as a time
        Assert.DoesNotContain(row.WaitsOn.Words.Args.Values, v => v.Contains(at.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        Assert.Equal(("lines.waits.limit-unknown", null), (plain.WaitsOn!.Words!.Key, plain.Deadline));   // no reset known
        var goOn = row.Acts.Single(a => a.Verb == "go-on");
        Assert.Equal("spare", goOn.Label.Args!["account"]);
        Assert.DoesNotContain(plain.Acts, a => a.Verb == "go-on");
        Assert.Equal(("lines.waits.place", null), (lost.WaitsOn!.Words!.Key, lost.Deadline));   // a wait to be placed that no limit ended is not a limit
        Assert.DoesNotContain(lost.Acts, a => a.Verb == "go-on");
    }

    [Fact]
    public void A_sessions_since_is_when_it_came_to_stand_where_it_stands_not_its_last_fact()
    {
        var t = DateTimeOffset.UnixEpoch;
        var facts = new (DateTimeOffset, SessionFact)[] { (t, Begun), (t.AddMinutes(1), Open), (t.AddMinutes(5), new Said(1, "w", Level.Ordinary, "root", null)), (t.AddMinutes(7), new PartTier(1, "x")) };

        var working = SessionRows.Describe("q", "T", SessionState.Of(facts)).First();
        var waiting = SessionRows.Describe("q", "T", SessionState.Of([.. facts, (t.AddMinutes(9), new TurnEnded(1, "done")), (t.AddMinutes(10), new Settled(1))])).First();

        Assert.Equal((RowState.Working, t.AddMinutes(1)), (working.State, working.Since));   // the turn began when the part opened; a word and a tier do not move it
        Assert.Equal((RowState.Waiting, t.AddMinutes(9)), (waiting.State, waiting.Since));
    }

    [Fact]
    public void An_ended_turn_is_one_line_the_newest_stays_whole_and_the_steps_that_matter_are_classed_so_none_is_folded_away()
    {
        var at = DateTimeOffset.UnixEpoch;
        SessionFact[] facts = [Open, new TurnEnded(1, "first\nand more"), new Said(1, "ok", Level.Ordinary, "root", null), new TurnEnded(1, "second"), new PartEnded(1, "Error"), new Submitted("abc"),
            new Finishing(2, "root-actor"), new TurnStopped(1, "root-actor")];

        var rows = StoryRows.Of("l", "T", [.. facts.Select(f => (at, f))], StoryRowsTests.Who).ToList();

        var entries = rows.Where(r => r.Id.Length == "story/l/000000".Length).ToList();
        Assert.Equal(["part", "turn", "told", "turn", "failure", "effect", "told", "told"], entries.Select(r => r.Class));
        Assert.Equal(["lines.story.finishing", "lines.story.turn-stopped"], entries.TakeLast(2).Select(r => r.Title.Words!.Key));   // root's presses are words of the window, never theirs
        Assert.Equal(Shape.Fold, entries[1].Shape);
        Assert.Equal("first", entries[1].Title.Authored);
        var inside = rows.Single(r => r.Id == entries[1].Children.Single());
        Assert.Equal(("first\nand more", Shape.SaidAgent), (inside.Title.Authored, inside.Shape));
        Assert.Equal((null, "lines.part.name"), (inside.Detail!.Authored, inside.Detail.Words?.Key));   // who said it is the agent's name in words, never its id
        Assert.Equal(Shape.SaidAgent, entries[3].Shape);   // the newest turn is what root reads
        Assert.All(entries.Where(r => r.Class is "failure" or "effect" or "told" or "part"), r => Assert.NotEqual(Shape.Fold, r.Shape));
    }

    [Fact]
    public void A_session_shows_its_newest_fifty_calls_and_its_row_counts_those_before_them()
    {
        var facts = Enumerable.Range(0, 60).Select(i => (SessionFact)new Called("say", $"word {i}", Outcome.Pass)).ToArray();

        var calls = StoryRows.Calls("q", [.. facts.Select(f => (DateTimeOffset.UnixEpoch, f))], _ => new Words("actor.root"), [], new HashSet<string>()).ToList();

        Assert.Equal(50, calls.Count);   // the newest fifty, so a long session re-sends no more
        Assert.Equal(("word 10", "word 59"), (calls[0].Title.Words?.Args?["words"], calls[^1].Title.Words?.Args?["words"]));
        var figures = SessionRows.Describe("q", "T", Of(facts), questionsEarlier: 3).First().Figures!;
        Assert.Equal((10L, 3L), (figures["calls-earlier"], figures["questions-earlier"]));   // and the questions about it Work no longer shows
    }
}

/// <summary>The presses on a live session, through its row source: what the builder is told after each, and what the story says of it.</summary>
[Trait("Category", "Process")]
public class SessionPressTests
{
    static CancellationToken Bound => World.Bound;

    static Press Of(string row, string verb, object? payload = null) => new(row, verb, payload is null ? null : JsonSerializer.SerializeToElement(payload));

    static IReadOnlyList<Row> Story(IReadOnlyList<SessionFact> facts) => [.. StoryRows.Of("l", "T", [.. facts.Select(f => (DateTimeOffset.UnixEpoch, f))], StoryRowsTests.Who)];

    [Fact]
    public async Task Stop_the_turn_tells_the_builder_nothing_no_nudge_follows_finish_starts_nothing_and_the_next_word_goes_on_in_its_conversation()
    {
        using var world = new World();
        var session = await world.Start("Wait", "stub:wait");   // the turn runs until it is cancelled
        var row = $"line/{session.Value}";

        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(row, "stop-turn"), Bound)).Refusal);   // the part has ended when the press returns
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(row, "finish") with { By = world.Actors.Root }, Bound)).Refusal);   // a session with no turn running: nothing starts

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<PartOpened>());   // nothing reopened the conversation
        Assert.Empty(facts.OfType<Sending>());   // the builder was told nothing, a nudge included
        Assert.Equal("1", world.Turns(session));
        var stopped = await World.RowWhere(world.SessionManager.Rows, r => r.Id == row);
        Assert.Equal((RowState.NeedsYou, "lines.waits.stopped"), (stopped.State, stopped.WaitsOn?.Words?.Key));
        Assert.DoesNotContain(Story(facts), r => r.Shape == Shape.SaidTo);   // the presses are root's acts, never words put in their mouth

        await world.SessionManager.SayAsync(session, "stub:say back to it", Level.Ordinary, world.Actors.Root, Bound);   // the next word takes the session on
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the next word's turn");
        facts = world.Facts(session);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(parts[0].Conversation, parts[1].Conversation);
        Assert.Equal("back to it", facts.OfType<TurnEnded>().First().Last);
        Assert.Equal(2, facts.OfType<Delivered>().Count(d => d.Word <= 2));   // the finish rode with it
    }

    [Fact]
    public async Task Finish_on_a_running_session_is_told_once_at_the_turns_end_in_Daoris_words_never_as_roots()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");   // the first turn is held until `release` exists
        var row = $"line/{session.Value}";
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(row, "finish") with { By = world.Actors.Root }, Bound)).Refusal);
        Assert.Empty(world.Facts(session).OfType<Sending>());   // no new turn now

        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(session, f => f.OfType<Requested>().Any(), "the turns after the finish");

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<TurnEnded>(), t => t.Last.Contains(Session.FinishWords, StringComparison.Ordinal));
        Assert.Equal("2", world.Turns(session));
        Assert.DoesNotContain(facts.OfType<Said>(), s => s.Words == Session.FinishWords);
        Assert.DoesNotContain(Story(facts), r => r.Shape == Shape.SaidTo);
    }

    [Fact]
    public async Task A_word_sent_now_is_told_exactly_once_and_stands_once_in_the_story_across_a_restart()
    {
        using var world = new World();
        var session = await world.Start("Wait", "stub:wait");
        await world.SessionManager.SayAsync(session, "look at the second file", Level.Ordinary, world.Actors.Root, Bound);
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of($"word/{session.Value}/1", "send-now") with { By = world.Actors.Root }, Bound)).Refusal);
        await world.Until(session, f => f.OfType<Requested>().Any(), "the turns after the word");

        world.Reopen();
        await world.SessionManager.SayAsync(session, "and the third file", Level.Ordinary, world.Actors.Root, Bound);   // the parked builder is woken by the next word, in its conversation: nothing is told again
        await world.Until(session, f => f.OfType<TurnEnded>().Any(t => t.Part == 3), "the turn after the restart");

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<TurnEnded>(), t => t.Last.Contains("look at the second file", StringComparison.Ordinal));
        Assert.Single(Story(facts), r => r.Title.Authored == "look at the second file");
    }

    [Fact]
    public async Task A_removed_word_is_never_told_and_a_reds_findings_are_neither_removed_nor_edited_from_the_queue()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");
        await world.SessionManager.SayAsync(session, "first", Level.Ordinary, world.Actors.Root, Bound);
        await world.SessionManager.SayAsync(session, "second", Level.Ordinary, world.Actors.Root, Bound);
        world.Delivery.Inject(new Red("checks", "b.txt is wrong."));
        await world.Until(session, f => f.OfType<Said>().Any(s => s.By == "delivery"), "the red kept");
        var queued = $"word/{session.Value}/";

        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(queued + "1", "remove") with { By = world.Actors.Root }, Bound)).Refusal);
        Assert.NotNull((await world.SessionManager.Rows.PressAsync(Of(queued + "3", "edit", new { words = "all green" }) with { By = world.Actors.Root }, Bound)).Refusal);
        Assert.NotNull((await world.SessionManager.Rows.PressAsync(Of(queued + "3", "remove") with { By = world.Actors.Root }, Bound)).Refusal);
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(session, f => f.OfType<TurnEnded>().Count() >= 2, "the turn the held words went in");

        var facts = world.Facts(session);
        var told = facts.OfType<TurnEnded>().ElementAt(1).Last;
        Assert.Contains("second", told);
        Assert.Contains("checks is red: b.txt is wrong.", told);
        Assert.DoesNotContain("first", told);
        Assert.DoesNotContain(Story(facts), r => r.Title.Authored == "first");   // the story says it was taken back, not that it was said
    }

    [Fact]
    public async Task A_queued_word_is_withdrawn_or_reworded_by_whoever_said_it_and_by_an_actor_holding_interrupt_and_by_no_one_else()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(ActorKind.Agent, null, new ActorScope("helper"));
        await world.SessionManager.SayAsync(session, "root's word", Level.Ordinary, world.Actors.Root, Bound);
        await world.SessionManager.SayAsync(session, "helper's word", Level.Ordinary, helper, Bound);
        var queued = $"word/{session.Value}/";

        Assert.NotNull((await world.SessionManager.Rows.PressAsync(Of(queued + "1", "remove") with { By = helper }, Bound)).Refusal);
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(queued + "2", "edit", new { words = "root's now" }) with { By = world.Actors.Root }, Bound)).Refusal);   // root holds interrupt: another's word is its to act on
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(queued + "2", "edit", new { words = "mine now" }) with { By = helper }, Bound)).Refusal);
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(queued + "1", "remove") with { By = world.Actors.Root }, Bound)).Refusal);
    }

    [Fact]
    public async Task A_word_is_stored_under_its_speakers_actor_and_the_story_names_that_actor_in_the_one_wording_of_an_actor()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(ActorKind.Agent, null, new ActorScope("helper", Agent: "codex"));
        await world.SessionManager.SayAsync(session, "from the helper", Level.Ordinary, helper, Bound);

        Assert.Equal(helper.Id, world.Facts(session).OfType<Said>().Single().By);
        var by = (await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Shape == Shape.SaidTo)).Detail!.Words!.Parts!["by"];
        Assert.Equal(("actor.holder", "codex"), (by.Key, by.Args!["agent"]));
    }

    [Fact]
    public async Task An_edited_word_is_told_in_its_new_text_across_a_restart_and_the_story_shows_that_text()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");
        await world.SessionManager.SayAsync(session, "stub:say old words", Level.Ordinary, world.Actors.Root, Bound);
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of($"word/{session.Value}/1", "edit", new { words = "stub:say new words" }) with { By = world.Actors.Root }, Bound)).Refusal);

        world.Reopen();
        await world.Until(session, f => f.OfType<TurnEnded>().Any() && f.OfType<Delivered>().Any(d => d.Word == 1), "the resumed turn with the word");

        var facts = world.Facts(session);
        Assert.Equal("new words", facts.OfType<TurnEnded>().First().Last);
        Assert.Equal("stub:say new words", Assert.Single(Story(facts), r => r.Shape == Shape.SaidTo).Title.Authored);
    }

    [Fact]
    public async Task Hand_over_is_a_menu_of_the_agents_with_a_ready_account_other_than_the_one_the_session_is_on()
    {
        using var world = new World();
        var session = await world.Start("Think", "Only think about it.");
        await world.Until(session, f => f.OfType<Requested>().Any(), "two commitless turns");
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.Offers("hand-over:stub-second"));
        Assert.DoesNotContain(row.Acts, a => a.Verb == "hand-over:stub");   // not the agent the session is on
        var act = row.Acts.Single(a => a.Verb == "hand-over:stub-second");
        Assert.Equal(("lines.act.hand-over", "lines.act.hand-to", "stub-second", false), (act.Menu!.Key, act.Label.Key, act.Label.Args!["agent"], act.Needs));
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(row.Id, "hand-over:stub-second") with { By = world.Actors.Root }, Bound)).Refusal);
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part on the named agent");
        Assert.Equal(["stub", TestAgents.StubSecond.Value], world.Facts(session).OfType<PartOpened>().Select(p => p.Agent));
    }

    [Fact]
    public async Task Go_on_now_leaves_the_picked_account_at_its_limit_for_the_ready_one_and_a_refusal_names_its_verb_and_reason()
    {
        using var world = new World(second: true);
        world.Pick = world.A;   // root's pick: a limit never leaves it by itself
        var session = await world.Start("Think", "Only think about it.");
        await world.Until(session, f => f.OfType<Requested>().Any(), "two commitless turns");
        await world.SessionManager.SayAsync(session, "stub:limit", Level.Ordinary, world.Actors.Root, Bound);   // this turn ends limited
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.Offers("go-on"));

        Assert.Equal("lines.refused.verb", (await world.SessionManager.Rows.PressAsync(Of(row.Id, "hand-over:nobody"), Bound)).Refusal?.Key);   // only the agents offered are handed to
        Assert.Null((await world.SessionManager.Rows.PressAsync(Of(row.Id, "go-on") with { By = world.Actors.Root }, Bound)).Refusal);
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 3, "the part on the ready account");   // the limited word woke the parked builder first

        var next = world.Facts(session).OfType<PartOpened>().Last();
        Assert.Equal(("stub 2", "agent"), (next.Account, next.Why));
    }
}
