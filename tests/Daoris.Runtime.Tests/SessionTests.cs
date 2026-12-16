using static Daoris.Runtime.SessionFact;

namespace Daoris.Runtime.Tests;

public sealed class SessionTests
{
    static readonly Session Running = Rig.Fold(Session.Fold(null, new Requested("s", "builder", new("w"), "work", "build", new("p"))),
        new Opened("s", 1, "builder", new("w"), new("p"), 7),
        new Entered("s", new(1, Entry.Instructions, "")), new Entered("s", new(2, Entry.Brief, "build")),
        new RunOpened("s", 1, new("p", Account: "day"), "m", Opening.Cold, Seeding.Native, [new(1, 1)], 100, 0),
        new TurnStarted("s", 1, 1, 2));
    static readonly Opened Reopen = new("s", 2, "builder", new("w"), new("p"), 8);

    [Fact]
    public void A_duplicate_settlement_does_nothing()
    {
        var work = Running with { State = SessionState.Working };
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
        Assert.Equal([4], lost.Waiting);
        Assert.Empty(lost.Offered);
    }

    [Fact]
    public void Settlement_records_only_unanswered_offers_as_unconfirmed_before_closing()
    {
        var work = Rig.Fold(Running, new Entered("s", new(3, Entry.Message, "missing"), 1),
            new Entered("s", new(4, Entry.Message, "expired"), 1), new Unconfirmed("s", 4));
        var step = Machine.On(work, null, new Input.Settled(1, null, null, 0));
        Assert.Equal(new Unconfirmed("s", 3), Assert.Single(step.Written.OfType<Unconfirmed>()));
        Assert.IsType<RunClosed>(step.Written.Last());
        Assert.Empty(step.After(work).Waiting);
    }

    [Fact]
    public void Reverse_receipts_during_the_next_turn_keep_the_first_turn_in_seed_and_resume_order()
    {
        var work = Rig.Fold(Running, new Entered("s", new(3, Entry.Message, "first"), 1),
            new Entered("s", new(4, Entry.Message, "second"), 1), new Entered("s", new(5, Entry.Said, "reply")),
            new TurnEnded("s", 1, 1, new(1, "p", null, "model", null), "yielded"),
            new Entered("s", new(6, Entry.Message, "next")), new TurnStarted("s", 1, 2, 6),
            new Taken("s", 4), new Taken("s", 3));
        Assert.Equal([1, 2, 3, 4, 5, 6], work.Assemble().Entries.Select(e => e.N));
        Assert.Equal([1, 2, 3, 4, 5], work.Covered);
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
