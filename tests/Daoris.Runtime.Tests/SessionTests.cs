using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Runtime.Tests;

public sealed class SessionTests
{
    static readonly Session Running = Rig.Fold(Session.Fold(null, new Requested("s", "builder", new("w"), "build", new("p"))),
        new Opened("s", 1, "builder", new("w"), new("p"), 7),
        new Entered("s", new(1, Entry.Instructions, "")), new Entered("s", new(2, Entry.Brief, "build")),
        new RunOpened("s", 1, new("p", Account: "day"), "m", Opening.Cold, Seeding.Native, [], 100, 0),
        new TurnStarted("s", 1, 1, 2));
    static readonly Opened Reopen = new("s", 2, "builder", new("w"), new("p"), 8);

    static readonly Session QuestionTurn = Rig.Fold(Running, Running.EndTurn("yielded"), new Entered("s", new(3, Entry.Question, "check")),
        new TurnStarted("s", 1, 2, 3), new Became("s", SessionState.Working));

    [Fact]
    public void Shutdown_preserves_a_started_question_for_recovery()
    {
        var closed = Machine.On(QuestionTurn, null, new Input.Settled(1, new(), Shutdown: true)).After(QuestionTurn);
        Assert.Equal(QuestionTurn.TakenQuestion, closed.TakenQuestion);
        Assert.True(closed.NeedsContinuation);
        Assert.Equal(0, closed.Cuts);
    }

    [Theory]
    [InlineData(WorkTake.Direct)]
    [InlineData(WorkTake.None)]
    public void Only_a_death_during_a_taken_question_charges_and_arms_backoff(WorkTake take)
    {
        var work = QuestionTurn;
        if (take == WorkTake.None)
            Assert.Contains(new Do.Interrupt(2), Machine.On(work, null, new Input.Withdrawn(), take: WorkTake.Lost).Then);
        var end = new Report.RunEnded("fell", 1);
        var request = Machine.On(work, null, new Input.FromRun(1, end), take: take);
        var step = Machine.On(work, null, new Input.Settled(1, Assert.Single(request.Then.OfType<Do.Close>()), end, 2), take: take);
        var after = step.After(work);
        if (take == WorkTake.Direct)
        {
            Assert.Equal(1, after.Cuts);
            Assert.Contains(new Do.Backoff(work.Attempt, work.Run), step.Then);
            Assert.Contains(new Do.Reply(RuntimeService.WorkInterrupted), step.Then);
        }
        else
        {
            Assert.Equal(0, after.Cuts);
            Assert.DoesNotContain(step.Then, a => a is Do.Backoff);
        }
    }

    [Fact]
    public void A_withdrawal_after_death_does_not_interrupt_a_disposing_driver()
    {
        var work = QuestionTurn;
        var lost = Machine.On(work, null, new Input.Withdrawn(), closing: true, take: WorkTake.Lost);
        Assert.IsType<Do.GiveBack>(Assert.Single(lost.Then));
    }

    [Fact]
    public void A_reset_received_during_park_runs_after_settlement()
    {
        var run = Running with { State = SessionState.Working };
        var waiting = Machine.On(run, null, new Input.FromRun(1, run.EndTurn("limited"))).After(run);
        var reset = Machine.On(waiting, null, new Input.Reset(1, 1, "continue"), closing: true);
        Assert.DoesNotContain(reset.Then, a => a is Do.Open or Do.Turn or Do.Admit);
        var step = Machine.On(reset.After(waiting), null, new Input.Settled(1, new()));
        Assert.Contains(new Do.Notify(), step.Then);
        Assert.Equal(Entry.Reset, step.After(reset.After(waiting)).NextInput?.Kind);
    }

    [Fact]
    public void A_stop_during_disposal_does_not_interrupt_the_closed_driver_or_publish_stopped_before_proof()
    {
        var run = Running with { State = SessionState.Working };
        var stop = new Verb.Stop();
        var request = Machine.On(run, stop, stop, closing: true);
        Assert.DoesNotContain(request.Then, a => a is Do.Interrupt or Do.Answer);
        Assert.Null(request.Terminal);
        var step = Machine.On(request.After(run), stop, new Input.Settled(1, new()));
        Assert.IsType<RunClosed>(step.Written[^2]);
        Assert.Equal(SessionState.Stopped, Assert.IsType<Became>(step.Written[^1]).State);
        Assert.IsType<Do.Answer>(step.VerbAnswer);
    }

    [Fact]
    public void Neither_a_resident_fault_nor_an_opening_fault_can_write_a_close_before_proof()
    {
        var opening = Session.Fold(new Session("s"), new SessionFact.RunOpening("s", 1, 1, "launch"));
        foreach (var run in new[] { opening, Running })
        {
            var step = Machine.On(run, null, new Input.Failed("fault"));
            Assert.DoesNotContain(step.Written, f => f is RunClosed or Closed);
            Assert.Contains(step.Then, a => a is Do.Close);
        }
    }

    [Fact]
    public void A_driver_cannot_supply_a_close_fact_and_a_duplicate_settlement_does_nothing()
    {
        var work = Running with { State = SessionState.Working };
        var falseClose = new RunClosed("s", 1, "early", RunCause.Runtime);
        Assert.Empty(Machine.On(work, null, new Input.FromRun(1, falseClose)).Written);
        var proof = new Input.Settled(1, new(Unexpected: true), new("gone"), 2);
        var settled = Machine.On(work, null, proof).After(work);
        Assert.Empty(Machine.On(settled, null, proof).Written);
    }

    [Fact]
    public void A_driver_calling_its_death_lost_still_costs_one_retry()
    {
        var work = Running with { State = SessionState.Working, Cuts = 1 };
        var step = Machine.On(work, null, new Input.Settled(1, new(Unexpected: true), new("lost"), 2));
        Assert.Equal(work.Cuts + 1, step.After(work).Cuts);
    }

    [Fact]
    public void Shutdown_cuts_a_turn_without_charging_it_and_recovery_continues_it_once()
    {
        var work = Running with { State = SessionState.Working };
        var stopped = Machine.On(work, null, new Input.Settled(1, new(), Shutdown: true)).After(work);
        Assert.Equal(work.Cuts, stopped.Cuts);
        var again = Machine.Recover(stopped, new Dictionary<string, Session>()).After(stopped);
        Assert.True(again.Continuing);
        Assert.Empty(Machine.Recover(again, new Dictionary<string, Session>()).Written);
    }

    [Fact]
    public void A_lost_work_turn_continues_once_without_charging_a_death()
    {
        var work = Session.Fold(Running, new Became("s", SessionState.Working));
        var recovered = Machine.Recover(work, new Dictionary<string, Session>()).After(work);
        Assert.True(recovered.Continuing);
        Assert.Equal(work.Cuts, recovered.Cuts);
        Assert.Empty(Machine.Recover(recovered, new Dictionary<string, Session>()).Written);
    }

    [Fact]
    public void The_window_follows_delivery_order_and_a_missed_offer_returns_ahead_of_later_input()
    {
        var message = new Entered("s", new(3, Entry.Message, "test"));
        var reply = new Entered("s", new(4, Entry.Said, "built"));
        var end = Running.EndTurn("yielded");
        var next = Rig.Fold(Running, message, reply, end, new TurnStarted("s", 1, 2, 3));
        Assert.Equal([1, 2, 4, 3], next.Assemble().Entries.Select(e => e.N));
        var offered = Session.Fold(Running, message with { Turn = 1 });
        Assert.Equal([1, 2], offered.Delivered);
        var missed = Rig.Fold(offered, reply, end, new Deferred("s", 3));
        Assert.Equal([1, 2, 4], missed.Delivered);
        Assert.Equal([3], missed.Waiting);
        var lost = Rig.Fold(offered, new Entered("s", new(4, Entry.Message, "land")), Running.EndTurn("cut"), new RunClosed("s", 1, "lost", RunCause.Lost));
        Assert.Equal([1, 2], lost.Delivered);
        Assert.Equal([3, 4], lost.Waiting);
    }

    [Fact]
    public void Reopening_keeps_the_transcript_but_drops_a_stopped_retry_and_an_unclosed_result()
    {
        var act = new ActId(1, 1, "a");
        var pending = Rig.Fold(Running, new ActIntended("s", act, ActClass.Door, Session.HandBack, "built", Catch.Decided),
            new ActEnded("s", act, ActEnd.Done, new(3, Entry.ActResult, "ok")));
        Assert.Equal("built", pending.Result);
        Assert.Empty(pending.Open);
        Assert.Null(Session.Fold(pending, Reopen).Result);

        var reopened = Rig.Fold(Running, Running.EndTurn("cut"), new RunClosed("s", 1, "lost", RunCause.Lost),
            new Entered("s", new(3, Entry.Continue, "continue")), new Became("s", SessionState.Queued), new Became("s", SessionState.Stopped), Reopen);
        Assert.Equal((2, 8L, 1, 1), (reopened.Attempt, reopened.Consumer, reopened.Run, reopened.Turn));
        Assert.Empty(reopened.Waiting);
        Assert.Equal([1, 2], reopened.Delivered);
    }

    [Fact]
    public void A_limit_counts_ends_in_the_same_scope_and_survives_reopening_until_a_normal_end()
    {
        var hit = new Limited("s", 1, null, null);
        var reported = Session.Fold(Running, hit);
        Assert.Equal(("day", 0), (reported.Limits.Current!.Account, reported.Limits.Current.Attempts));
        var limited = Rig.Fold(reported, hit, Running.EndTurn("limited"));
        Assert.Equal(1, Rig.Fold(limited, new RunClosed("s", 1, "closed", RunCause.Runtime), Reopen).Limits.Current!.Attempts);
        var other = Rig.Fold(limited, hit with { Account = "other" }, Running.EndTurn("limited"));
        Assert.Equal(("other", 1), (other.Limits.Current!.Account, other.Limits.Current.Attempts));
        Assert.Null(Session.Fold(limited, Running.EndTurn("yielded")).Limits.Current);
    }
}
