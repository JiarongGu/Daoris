using Daoris.Drivers.Tests;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Daoris.Work;
using Xunit;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Sessions.Tests;

/// <summary>A provider failure that passes: the same conversation again after 1, 2, 4, 8 and 16 minutes, root never asked for it.</summary>
[Trait("Category", "Process")]
public class TransientTests
{
    static CancellationToken Bound => World.Bound;

    [Fact]
    public void The_waits_are_1_2_4_8_and_16_minutes_then_none()
    {
        Assert.Equal([1, 2, 4, 8, 16], Enumerable.Range(0, 5).Select(made => Decider.RetryDelay(made)!.Value.TotalMinutes));
        Assert.Null(Decider.RetryDelay(5));
    }

    [Fact]
    public async Task A_part_that_ends_transient_is_retried_in_the_same_conversation_by_its_timer_after_1_then_2_minutes_the_held_word_goes_with_it_and_nobody_is_asked()
    {
        using var world = new World();
        var session = await world.Start("Add w", "stub:overloaded");   // the first turn meets the provider's failure
        await world.Until(session, f => f.OfType<Retrying>().Any(), "the transient end and its first wait");
        var down = Path.Combine(world.StubHome, "provider-down");
        File.WriteAllText(down, "");   // down for the next try, whether that part ends at its open (the word stays held) or after taking the word: which of the two is the run's timing
        await world.SessionManager.SayAsync(session, "remember the second file", Level.Ordinary, world.Actors.Root, Bound);   // held
        await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "line" && r.State == RowState.Waiting);

        async Task Parts(TimeSpan wait, int count)   // only the clock moves: the bus's timer opens the try, no look is asked for
        {
            await world.UntilDue(session, world.Clock.Now + wait);   // not before the wait is out
            world.Clock.Now += wait;
            await world.Until(session, f => f.OfType<PartOpened>().Count() == count, $"{count} parts");
        }
        await Parts(TimeSpan.FromMinutes(1), 2);
        await world.Until(session, f => f.OfType<Retrying>().Count() == 2, "the word's try failing too, and its wait");
        File.Delete(down);   // the provider is back for the second try
        await Parts(TimeSpan.FromMinutes(2), 3);   // the second wait is two minutes
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the turn that answers");

        // As of that first turn's end: the turn ends with no commit, so the session goes on (a nudge, and a second idle turn that asks the build supervisor), which is no business of this test.
        var all = world.Facts(session);
        var facts = all.Take(all.TakeWhile(f => f is not TurnEnded).Count() + 1).ToList();
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(["start", "transient", "transient"], parts.Select(p => p.Why));
        Assert.Single(parts.Select(p => p.Conversation).Distinct());
        Assert.Single(facts.OfType<Delivered>(), d => d.Word == 1);   // the held word was delivered, once
        Assert.DoesNotContain(facts.OfType<Requested>(), r => r.Topic is "grant" or "transient");   // a provider's failure that passes is nobody's to answer, as of that turn
    }

    /// <summary>A session that failed transient and is waiting its first try, then the host ending (what a crash leaves) and starting again.</summary>
    static async Task<SessionId> FailedAndReopened(World world, string brief, Action<Daoris.Kernel.FactLog<SessionFact>>? tamper = null)
    {
        var session = await world.Start("Add w", brief);
        await world.Until(session, f => f.OfType<Retrying>().Any(), "the transient end and its first wait");
        tamper?.Invoke(new Daoris.Kernel.FactLog<SessionFact>(Path.Combine(world.Scratch.Sub("lines-state"), "sessions"), session.Value, world.Clock));
        world.Reopen();
        return session;
    }

    [Fact]
    public async Task A_retry_due_is_read_from_the_part_that_ended_not_from_the_wait_so_a_fact_that_cleared_the_wait_and_a_restart_do_not_lose_it()
    {
        using var world = new World();
        var session = await FailedAndReopened(world, "stub:overloaded", log => log.Append(new Waits("fault:something else")));   // the wait is overwritten, as a Sending or a fault does

        world.Clock.Now += TimeSpan.FromSeconds(61);   // only the clock moves: the bus's timer wakes the session
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the try after the restart");

        Assert.Equal("transient", world.Facts(session).OfType<PartOpened>().Last().Why);
    }

    [Fact]
    public async Task A_part_that_ended_transient_with_no_conversation_is_retried_as_a_briefed_part_and_told_the_failure()
    {
        using var world = new World();
        var ledger = await world.Session("Add b", "Only think about it.");
        var copy = await world.Copies.TakeAsync(new CopyRequest(World.Id, ledger.Value, "main", ledger.Value), Bound);   // the session's own copy, as its start takes it
        var log = new Daoris.Kernel.FactLog<SessionFact>(Path.Combine(world.Scratch.Sub("lines-state"), "sessions"), ledger.Value, world.Clock);
        log.Append(new Started(World.Id.Value, await world.Copies.HeadOfAsync(copy, Bound), copy.Id, copy.Path, "stub", "main"));
        log.Append(new PartOpened(1, "stub", "a", world.A.Value, "", "start"));   // the session never opened: no conversation
        log.Append(new PartEnded(1, "Transient", "API Error: 529 overloaded_error"));
        log.Append(new Retrying(1, 1, world.Clock.Now.AddMinutes(1)));
        world.Reopen();
        var session = new SessionId(ledger.Value);

        world.Clock.Now += TimeSpan.FromSeconds(61);   // only the clock moves: the bus's timer wakes the session
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the briefed part's turn");

        var opened = world.Facts(session).OfType<PartOpened>().Last();
        Assert.Equal(("transient", 2), (opened.Why, opened.Part));
        Assert.NotEqual("", opened.Conversation);
        var told = world.Facts(session).OfType<TurnEnded>().First().Last;
        Assert.Contains("not your memory", told);
        Assert.Contains("529", told);
    }

    [Fact]
    public async Task A_hand_over_asked_during_the_wait_goes_ahead_at_the_try()
    {
        using var world = new World();
        var session = await FailedAndReopened(world, "stub:overloaded");
        await world.SessionManager.HandOverAsync(session, TestAgents.StubSecond, world.Actors.Root, Bound);

        world.Clock.Now += TimeSpan.FromSeconds(61);   // only the clock moves: the bus's timer wakes the session
        await world.Until(session, f => f.OfType<PartOpened>().Count() == 2, "the part after the wait");

        Assert.Equal("stub-second", world.Facts(session).OfType<PartOpened>().Last().Agent);
    }

    [Fact]
    public async Task A_try_whose_open_fails_is_tried_again_for_its_own_reason_and_never_told_the_limit_lifted()
    {
        using var world = new World();
        var session = await FailedAndReopened(world, "stub:overloaded");
        world.Flaky.Fail = 1;
        world.Clock.Now += TimeSpan.FromSeconds(61);   // only the clock moves: the bus's timer wakes the session
        await world.Until(session, f => f.OfType<MoveFailed>().Any(), "the failed open");

        world.Clock.Now += TimeSpan.FromMinutes(2);
        await world.Until(session, f => f.OfType<TurnEnded>().Any(), "the turn after the second try");

        Assert.Equal("transient", world.Facts(session).OfType<PartOpened>().Last().Why);
        var told = world.Facts(session).OfType<TurnEnded>().First().Last;
        Assert.DoesNotContain("limit on your account", told);
        Assert.Contains("529", told);
    }

    /// <summary>Spends the five tries: each wait comes, its try fails again.</summary>
    static async Task SpendAsync(World world, SessionId session)
    {
        foreach (var minutes in new[] { 1, 2, 4, 8, 16 })
        {
            var ended = world.Facts(session).OfType<PartEnded>().Count(e => e.How == "Transient");
            world.Clock.Now += TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(1);
            await world.Until(session, f => f.OfType<PartEnded>().Count(e => e.How == "Transient") > ended, "the try ending again");
            await world.Until(session, f => f.Last() is Retrying or Requested or Waits { Why: "ended:Transient" }, "its Retrying, or the spent wait");
        }
    }

    [Fact]
    public async Task A_word_once_the_tries_are_spent_tries_again_and_a_turn_that_ends_well_takes_the_episodes_question_so_a_late_yes_to_it_never_reaches_the_next()
    {
        using var world = new World();
        world.Supervised = true;
        var down = Path.Combine(world.StubHome, "provider-down");
        File.WriteAllText(down, "");
        var session = await world.Start("Add w", "Only think about it.");
        await world.Until(session, f => f.OfType<Retrying>().Any(), "the first wait");
        await SpendAsync(world, session);
        await world.Until(session, f => f.OfType<Requested>().Any(a => a.Topic == "transient"), "the supervisor asked");
        var first = world.Facts(session).OfType<Requested>().Where(a => a.Topic == "transient").Select(a => new Asked(a.Question!, a.Request!)).Single();

        File.Delete(down);
        await world.SessionManager.SayAsync(session, "go on", Level.Ordinary, world.Actors.Root, Bound);   // only the word: no look, no clock
        await world.Until(session, f => f.OfType<Settled>().Any(), "the word's try, ending well");
        await world.Work.HeardAsync(first, Bound);   // returns once the session withdrew the question
        await Assert.ThrowsAsync<WorkRefusedException>(() => world.Work.AnswerAsync(first, Outcome.Pass, "try again", world.Actors.Root, Bound));   // a late yes, to the episode that turn ended: its question was taken

        File.WriteAllText(down, "");
        await world.SessionManager.SayAsync(session, "and the next", Level.Ordinary, world.Actors.Root, Bound);   // a new episode
        await world.Until(session, f => f.OfType<Retrying>().Count() == 6, "the next episode's first wait");
        await SpendAsync(world, session);
        await world.Until(session, f => f.OfType<Requested>().Count(a => a.Topic == "transient") == 2, "the supervisor asked again");

        Assert.Equal("withdrawn by its asker", (await world.Work.HeardAsync(first, Bound)).Words);
        Assert.NotEqual(first.Value, world.Facts(session).OfType<Requested>().Last(a => a.Topic == "transient").Question);
    }

    [Fact]
    public async Task Once_the_five_tries_are_spent_the_build_supervisors_answer_is_read_a_yes_is_another_round_and_a_no_reaches_root()
    {
        using var world = new World();
        world.Supervised = true;
        File.WriteAllText(Path.Combine(world.StubHome, "provider-down"), "");   // the provider fails every request until the file is gone
        var session = await world.Start("Add w", "Only think about it.");
        await world.Until(session, f => f.OfType<Retrying>().Any(), "the first wait");
        await SpendAsync(world, session);
        await world.Until(session, f => f.OfType<Requested>().Any(a => a.Topic == "transient"), "the supervisor asked");
        await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "line" && r.State == RowState.Waiting);   // the supervisor has it, not root

        await world.Answer(session, Outcome.Pass, "try again");   // yes: another round of tries
        await world.Until(session, f => f.OfType<Retrying>().Count() == 6, "the next round's first wait");
        await SpendAsync(world, session);
        await world.Until(session, f => f.OfType<Requested>().Count(a => a.Topic == "transient") == 2, "the supervisor asked again");
        await world.Answer(session, Outcome.Refused, "enough");   // no: root, the final exit

        await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "line" && r.State == RowState.NeedsYou);
        Assert.Equal(10, world.Facts(session).OfType<Retrying>().Count());
        Assert.Equal([Outcome.Pass, Outcome.Refused], world.Facts(session).OfType<Replied>().Select(r => r.Outcome));   // each answer the session took is its one fact
    }

    [Fact]
    public async Task A_no_from_the_supervisor_ends_with_its_episode_so_a_turn_that_ends_well_and_a_new_episode_ask_the_supervisor_again()
    {
        using var world = new World();
        world.Supervised = true;
        var down = Path.Combine(world.StubHome, "provider-down");
        File.WriteAllText(down, "");
        var session = await world.Start("Add w", "Only think about it.");
        await world.Until(session, f => f.OfType<Retrying>().Any(), "the first wait");
        await SpendAsync(world, session);
        await world.Until(session, f => f.OfType<Requested>().Any(a => a.Topic == "transient"), "the supervisor asked");
        await world.Answer(session, Outcome.Refused, "enough");   // no: root's
        await world.Until(session, f => f.OfType<Replied>().Any(), "the no taken");

        File.Delete(down);
        await world.SessionManager.SayAsync(session, "go on", Level.Ordinary, world.Actors.Root, Bound);
        await world.Until(session, f => f.OfType<Settled>().Any(), "the word's try, ending well");
        File.WriteAllText(down, "");
        await world.SessionManager.SayAsync(session, "and the next", Level.Ordinary, world.Actors.Root, Bound);   // a new episode
        await world.Until(session, f => f.OfType<Retrying>().Count() == 6, "the next episode's first wait");
        await SpendAsync(world, session);
        await world.Until(session, f => f.OfType<Requested>().Count(a => a.Topic == "transient") == 2, "the next episode asks the supervisor");
    }
}
