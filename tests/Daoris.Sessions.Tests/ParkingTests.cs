using Daoris.Drivers;
using Daoris.Drivers.Tests;
using Daoris.Delivery;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>A session whose builder has nothing to do ends its agent process and gives its place back; the next word resumes the same conversation (docs/rebuild/31-parking.md).</summary>
[Trait("Category", "Process")]
public class ParkingTests
{
    static CancellationToken Bound => World.Bound;

    static bool Parked(IReadOnlyList<SessionFact> facts, int count = 1) => facts.OfType<PartEnded>().Count(e => e.How == "Parked") >= count;

    /// <summary>A session whose builder said its ask needs no commit, so the end of its turn tells nothing: it parks, with its process and place gone.</summary>
    static async Task<SessionId> AtRest(World world)
    {
        var session = await world.Start("Look", "Say what main holds and change nothing. stub:hold");
        var done = world.Spy.Started.Last(r => r.Prompt.Contains("stub:hold")).Tools.Single(t => t.Name == "done");
        Assert.StartsWith("Noted", await done.Handler(new Dictionary<string, string> { ["why"] = "it asks for a report only" }, Bound));
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(session, f => Parked(f), "the part parked");
        return session;
    }

    /// <summary>A session that committed and waits for its landing, which another landing on the line holds off: it parks. Disposing the place lets its landing go.</summary>
    static async Task<(SessionId Session, AdmissionLease Landing)> AtLanding(World world)
    {
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.AdmissionRequest.Key("land.r.main", "someone else"), Bound);
        var session = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(session, f => Parked(f), "the part parked");
        return (session, landing);
    }

    static Task Say(World world, SessionId session, string words) => world.SessionManager.SayAsync(session, words, Level.Ordinary, world.Actors.Root, Bound);

    static async Task Press(World world, string row, string verb) =>
        Assert.Null((await world.SessionManager.Rows.PressAsync(new Press(row, verb, null, By: world.Actors.Root), Bound)).Refusal);

    static bool Faulted(IReadOnlyList<SessionFact> facts) => facts.OfType<Waits>().Any(w => w.Why.StartsWith("fault:", StringComparison.Ordinal));

    [Fact]
    public async Task A_turn_that_ends_with_nothing_to_tell_ends_its_part_parked_gives_its_place_to_a_session_waiting_for_memory_and_its_row_says_what_it_waits_for()
    {
        using var world = new World();
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.AdmissionRequest.Key("land.r.main", "someone else"), Bound);
        var first = await world.Start("Add b", "stub:hold\nstub:build b.txt feature");
        world.Machine.Memory = 1;
        var second = await world.Start("Add c", "stub:say done");
        await world.Waiting(second);   // the first holds the place the memory has no room beside
        Assert.Empty(world.Facts(second).OfType<PartOpened>());

        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(second, f => f.OfType<TurnEnded>().Any(), "the second session admitted once the first parked");

        var facts = world.Facts(first);
        Assert.Equal(["Parked"], facts.OfType<PartEnded>().Select(e => e.How));
        Assert.Single(facts.OfType<PartOpened>());
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{first.Value}" && r.WaitsOn?.Words?.Key == "lines.waits.landing");
        Assert.Equal(RowState.Waiting, row.State);
        var part = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"part/{first.Value}/1" && r.State == RowState.Done);
        Assert.Equal("lines.end.parked", part.Detail!.Words!.Parts!["kind"].Key);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_word_held_when_the_turn_ends_is_told_in_the_same_part_and_the_part_parks_after_it()
    {
        using var world = new World();
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.AdmissionRequest.Key("land.r.main", "someone else"), Bound);
        var session = await world.Start("Add b", "stub:hold\nstub:build b.txt feature");
        await Say(world, session, "and remember this");
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(session, f => Parked(f) && f.OfType<TurnEnded>().Count() == 2, "the word's turn and the park after it");

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<PartOpened>());
        Assert.Single(facts.OfType<Delivered>(), d => d.Word == 1);
        Assert.Contains("remember this", facts.OfType<TurnEnded>().Last().Last);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_word_to_a_parked_session_opens_one_part_in_the_same_conversation_on_the_same_account_told_that_word_alone_and_two_words_while_its_ticket_waits_open_one_part()
    {
        using var world = new World();
        var (session, landing) = await AtLanding(world);
        var before = world.Facts(session).OfType<PartOpened>().Single();
        var busy = await world.Busy();
        await Say(world, session, "first word");
        await world.Waiting(session);   // the wake asks for a place like any part, and holds nothing while it waits
        Assert.Single(world.Facts(session).OfType<PartOpened>());
        await Say(world, session, "second word");   // its wake keeps the one ask

        await busy.DisposeAsync();
        await world.Until(session, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the woken part's turn");

        var parts = world.Facts(session).OfType<PartOpened>().ToList();
        Assert.Equal(["start", "wake"], parts.Select(p => p.Why));
        Assert.Equal((before.Conversation, before.AccountId), (parts[1].Conversation, parts[1].AccountId));
        var told = world.Spy.Started.Last();
        Assert.Equal(before.Conversation, told.ResumeConversation);
        Assert.Contains("first word", told.Prompt);
        Assert.Contains("second word", told.Prompt);
        Assert.DoesNotContain("not your memory", told.Prompt);   // resumed, never briefed
        Assert.DoesNotContain(Session.RestartWords, told.Prompt);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_restart_while_a_session_is_parked_opens_nothing_and_tells_nothing_and_the_next_word_wakes_it()
    {
        using var world = new World();
        var session = await AtRest(world);

        world.Reopen();
        await Say(world, session, "go on");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the woken part's turn");

        var facts = world.Facts(session);
        Assert.Equal(["start", "wake"], facts.OfType<PartOpened>().Select(p => p.Why));   // no restart part in between
        Assert.DoesNotContain(facts.OfType<PartEnded>(), e => e.How == "Lost");
        Assert.DoesNotContain(world.Spy.Started, r => r.Prompt.Contains(Session.RestartWords));
        Assert.Single(world.Spy.Started);   // this host started one agent: the woken part's
    }

    [Fact]
    public async Task A_wake_whose_account_is_at_its_limit_waits_with_the_limits_row_and_goes_on_in_the_conversation_at_the_reset()
    {
        using var world = new World();
        var session = await AtRest(world);
        var before = world.Facts(session).OfType<PartOpened>().Single();
        world.Accounts.Record(world.A, new Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));
        await Say(world, session, "go on");

        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.WaitsOn?.Words?.Key == "lines.waits.limit");
        Assert.Equal((RowState.Waiting, "stub 1"), (row.State, row.WaitsOn!.Words!.Args!["account"]));
        Assert.Single(world.Facts(session).OfType<PartOpened>());
        var reset = world.Accounts.Of(TestAgents.Stub).Single().LimitedUntil!.Value;
        await world.UntilDue(session, reset);
        world.Clock.Now = reset;
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part at the reset");

        var woken = world.Facts(session).OfType<PartOpened>().Last();
        Assert.Equal(("wake", before.Conversation), (woken.Why, woken.Conversation));
    }

    [Fact]
    public async Task A_wake_whose_resume_is_refused_opens_the_briefed_part_told_the_word()
    {
        using var world = new World();
        var session = await AtRest(world);
        var first = world.Facts(session).OfType<PartOpened>().Single();
        File.Delete(Path.Combine(world.StubHome, "conversations", first.Conversation));   // a conversation the agent no longer has: its resume is refused
        await Say(world, session, "remember the second file");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(t => t.Part == 3), "the briefed part's turn");

        var facts = world.Facts(session).ToList();
        Assert.Equal(["start", "wake", "retry"], facts.OfType<PartOpened>().Select(p => p.Why));
        var told = facts.OfType<TurnEnded>().Single(t => t.Part == 3).Last;   // the stub echoes the first prompt
        Assert.Contains("not your memory", told);
        Assert.Contains("remember the second file", told);
        Assert.True(facts.FindIndex(f => f is Delivered) > facts.FindIndex(f => f is PartOpened { Part: 3 }));   // the part that ended at its open took nothing: the word was kept for the next
    }

    [Fact]
    public async Task After_a_restart_a_hand_over_of_a_parked_session_opens_the_named_agent_on_the_copy_the_session_takes_again()
    {
        using var world = new World();
        var session = await AtRest(world);

        world.Reopen();   // the restart freed the session's copy
        world.SignInSecond();
        File.WriteAllText(Path.Combine(world.Scratch.Sub("second-home"), "release"), "");   // the brief's hold lets go at once
        await world.SessionManager.HandOverAsync(session, TestAgents.StubSecond, world.Actors.Root, Bound);
        await world.Until(session, f => Parked(f, 2) || Faulted(f), "the handed-over part's turn settled");

        var facts = world.Facts(session);
        Assert.False(Faulted(facts));   // its settle read the head of a copy the session holds
        Assert.Equal(("stub-second", "agent"), (facts.OfType<PartOpened>().Last().Agent, facts.OfType<PartOpened>().Last().Why));
    }

    [Fact]
    public async Task After_a_restart_finish_of_a_parked_session_that_needs_no_commit_ends_it_with_nothing_to_land()
    {
        using var world = new World();
        var session = await AtRest(world);

        world.Reopen();
        await Press(world, $"line/{session.Value}", "finish");
        await world.Until(session, f => f.OfType<Stopped>().Any(), "the line finished");
        Assert.Single(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public async Task After_a_restart_words_for_a_parked_session_return_while_its_copy_is_taken_again_and_the_part_opens_when_the_take_ends()
    {
        using var world = new World();
        var session = await AtRest(world);

        world.HeldTakes = new(TaskCreationOptions.RunContinuationsAsynchronously);   // the copy's take waits in the keeper's queue
        world.Reopen();
        var quick = TimeSpan.FromSeconds(10);
        await Say(world, session, "go on").WaitAsync(quick);   // the session's gate is never held across the take
        await Say(world, session, "and this").WaitAsync(quick);
        Assert.Single(world.Facts(session).OfType<PartOpened>());

        world.HeldTakes.SetResult();
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part opened on the copy taken again");
    }

    [Fact]
    public async Task A_copy_taken_again_into_another_slot_after_a_restart_is_where_the_next_part_opens()
    {
        using var world = new World();
        var session = await AtRest(world);
        var first = world.Facts(session).OfType<Started>().Single().CopyPath;

        world.HeldTakes = new(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Reopen();
        await world.Copies.TakeAsync(new CopyRequest(World.Id, "other", "main", "test"), Bound);   // the slot the session had is taken by another meanwhile
        world.HeldTakes.SetResult();
        await Say(world, session, "go on");
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part opened on the copy taken again");

        Assert.NotEqual(first, world.Spy.Started.Single().WorkingDirectory);   // the retaken copy's own path, not the slot the session first held
    }

    [Fact]
    public async Task A_restart_that_finds_a_turn_ended_and_not_settled_ends_its_part_lost_and_goes_on_with_a_restart_turn()
    {
        using var world = new World();
        world.Delivery.FailSubmits = true;   // every settle fails until the restart: the turn's end is written, its decision is not, and no retry settles it first
        var session = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(session, Faulted, "the failed settle");

        world.Reopen();
        // The restart leaves no turn undecided: either it opens a restart turn that decides it, or (its submit now passing) it settles it at once.
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2 || f.OfType<Settled>().Any(), "the turn decided after the restart");
        var facts = world.Facts(session);
        if (facts.OfType<PartOpened>().Count() == 2) Assert.Equal("restart", facts.OfType<PartOpened>().Last().Why);
        await world.Until(session, f => f.OfType<PartEnded>().Any(), "the old part ended");
        Assert.Equal("Lost", world.Facts(session).OfType<PartEnded>().First().How);
    }

    [Fact]
    public async Task Finish_of_a_parked_session_wakes_it_told_the_finish_words()
    {
        using var world = new World();
        var (session, landing) = await AtLanding(world);

        await Press(world, $"line/{session.Value}", "finish");
        await world.Until(session, f => f.OfType<TurnEnded>().Any(t => t.Part == 2), "the woken part's turn");
        Assert.Equal(["start", "wake"], world.Facts(session).OfType<PartOpened>().Select(p => p.Why));
        Assert.Contains(Session.FinishWords, world.Spy.Started.Last().Prompt);
        await landing.DisposeAsync();
    }

    [Fact]
    public async Task A_word_taken_back_while_its_wake_waits_at_a_limit_leaves_the_session_parked_with_no_wait_for_a_place()
    {
        using var world = new World();
        var session = await AtRest(world);
        world.Accounts.Record(world.A, new Limited(world.Clock.Now, null, world.Clock.Now + TimeSpan.FromHours(2), "limit"));
        await Say(world, session, "go on");
        Assert.Contains(world.Facts(session).OfType<Waits>(), w => w.Why == Session.PlaceWait);

        await Press(world, $"word/{session.Value}/1", "remove");
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.WaitsOn?.Words?.Key == SessionManagerWords.WaitsDone);   // the builder said done: the row waits for root, not for a place
    }

    [Fact]
    public async Task A_word_for_a_parked_session_that_exited_opens_no_part()
    {
        using var world = new World();
        var session = await AtRest(world);
        await world.Work.ExitAsync(session, null, "not wanted", world.Actors.Root, Bound);

        await Say(world, session, "go on");
        Assert.Single(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public void A_word_marked_sending_for_a_part_that_never_opened_leaves_a_parked_session_idle()
    {
        SessionFact[] facts = [new Started("r", "base", "c", "p", "stub", "main"), new PartOpened(1, "stub", "a", "a-id", "conv", "start"), new TurnEnded(1, "done"), new Settled(1),
            new PartEnded(1, "Parked"), new Said(1, "go on", Level.Ordinary, "root", null), new Sending(1)];   // a kill before the woken part's PartOpened
        var state = SessionState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)));
        Assert.Equal((true, false), (state.Parked, state.Running));   // a turn runs only in an open part
    }

    [Fact]
    public async Task A_stop_while_the_copy_is_taken_again_returns_at_once_and_leaves_no_slot_leased_to_the_session()
    {
        using var world = new World();
        var session = await AtRest(world);
        world.HeldTakes = new(TaskCreationOptions.RunContinuationsAsynchronously);   // the take is inside the keeper's make: nothing stops it now
        world.Reopen();

        await world.SessionManager.StopAsync(session, "stopped", world.Actors.Root, Bound).WaitAsync(World.Patience);
        world.HeldTakes.SetResult();
        world.Machine.Disk = 1;   // no new slot: the one the session's take made or found must be free again
        await world.Copies.TakeAsync(new Daoris.Copies.CopyRequest(new RepoId("r"), "other-branch", "main", "other"), Bound).WaitAsync(World.Patience);
    }

    [Fact]
    public async Task A_finish_while_the_copy_is_taken_again_waits_for_the_take_alone_and_then_ends_the_session_with_nothing_to_land()
    {
        using var world = new World();
        var session = await AtRest(world);
        world.HeldTakes = new(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Reopen();

        var finishing = world.SessionManager.Rows.PressAsync(new Press($"line/{session.Value}", "finish", null, By: world.Actors.Root), Bound);
        await Assert.ThrowsAsync<TimeoutException>(() => finishing.WaitAsync(TimeSpan.FromMilliseconds(500)));   // the take is not done
        world.HeldTakes.SetResult();
        Assert.Null((await finishing.WaitAsync(World.Patience)).Refusal);
        await world.Until(session, f => f.OfType<Stopped>().Any(), "the line finished");
        Assert.Single(world.Facts(session).OfType<PartOpened>());
    }

    [Fact]
    public async Task A_take_that_fails_after_a_restart_is_tried_again_by_the_sessions_timer_a_finish_meanwhile_is_refused_and_the_wait_clears()
    {
        using var world = new World();
        var session = await AtRest(world);
        world.HeldTakes = new(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Reopen();
        world.HeldTakes.SetException(new IOException("git would not do that"));
        await world.Until(session, Faulted, "the failed take");

        Assert.NotNull((await world.SessionManager.Rows.PressAsync(new Press($"line/{session.Value}", "finish", null, By: world.Actors.Root), Bound)).Refusal);   // its copy cannot be read: refused, never a Finishing word
        Assert.Empty(world.Facts(session).OfType<Finishing>());
        world.Taking.Hold = null;
        world.Clock.Now += TimeSpan.FromMinutes(2);   // the usual first try again
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.WaitsOn?.Words?.Key == SessionManagerWords.WaitsDone);
    }

    [Fact]
    public async Task A_landing_seen_while_a_session_is_parked_closes_it_and_opens_no_part()
    {
        using var world = new World();
        var (session, landing) = await AtLanding(world);

        await landing.DisposeAsync();
        await world.Delivery.LookAsync(Bound);
        await world.Until(session, f => f.OfType<Closed>().Any(), "the session closed");

        var facts = world.Facts(session);
        Assert.Single(facts.OfType<PartOpened>());
        Assert.Equal(["Parked"], facts.OfType<PartEnded>().Select(e => e.How));
        Assert.Empty(world.Spy.Started.Skip(1));
    }
}
