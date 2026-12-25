using Daoris.Runtime.Protocol;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Runtime.Tests;

public sealed class SessionTests
{
    static readonly Session Running = Start(false);
    static Session Start(bool readOnly) => Rig.Fold(Session.Fold(null,
        new Requested("s", "builder", new("w"), "work", "build", new("p")) { ReadOnly = readOnly }),
        new Opened("s", 1, "builder", new("w"), new("p"), 7),
        new Entered("s", new(1, Entry.Instructions, "")), new Entered("s", new(2, Entry.Brief, "build")),
        new RunOpened("s", 1, new("p", Account: "day"), "m", Opening.Cold, Seeding.Native, [new(1, 1)], 100, 0),
        new TurnStarted("s", 1, 1, 2));
    static readonly Opened Reopen = new("s", 2, "builder", new("w"), new("p"), 8);

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(2, 1, false)]
    public void Only_the_current_reading_turn_can_signal_hand_back(int run, int turn, bool accepted)
    {
        var act = new ActId(1, 1, "read");
        var pending = Session.Fold(Start(true), new ActIntended("s", act, ActClass.Door, Session.HandBack, "pass", Catch.Decided))
            with { Run = run, Turn = turn, State = SessionState.Acting };
        var reply = new Stored(8, 1, default, new Message(RuntimeProtocol.Done, "s"));
        var step = Machine.On(pending, null, new Input.Published(act, new(7, reply, null, null, null)));
        var signal = Assert.Single(step.Written.OfType<ActEnded>());
        var after = step.After(pending);
        Assert.Equal(accepted, signal.HandedBack);
        Assert.Equal(signal.HandedBack, after.Reader!.HandedBack);
        Assert.Equal(accepted, !after.Turning);
        Assert.Equal(accepted ? "pass" : null, after.Result);
    }

    [Theory]
    [InlineData(true, Entry.Message)]
    [InlineData(false, Entry.Answer)]
    public void A_result_before_the_next_input_is_neither_a_final_verdict_nor_a_close(bool reader, string kind)
    {
        var act = new ActId(1, 1, "read");
        var s = Rig.Fold(Start(reader), new ActIntended("s", act, ActClass.Door, Session.HandBack, "first", Catch.Decided),
            new Entered("s", new(3, kind, "correction", From: RuntimeProtocol.Person))) with { State = SessionState.Acting };
        var result = new Stored(8, 1, default, new Message(RuntimeProtocol.Done, "s"));
        var step = Machine.On(s, null, new Input.Published(act, new(7, result, null, null, null)));
        Assert.False(Assert.Single(step.Written.OfType<ActEnded>()).HandedBack);
        s = step.After(s);
        var next = Machine.On(s, null, new Input.FromRun(1, s.EndTurn("yielded")));
        Assert.Equal(3, Assert.Single(next.Written.OfType<TurnStarted>()).Input);
        Assert.Null(next.After(s).Result);
        if (reader) Assert.Contains("hand back", Assert.Single(next.Then.OfType<Do.Turn>()).Input.Underway);
    }

    [Fact]
    public void Taking_the_last_correction_back_leaves_the_current_verdict_in_force()
    {
        var act = new ActId(1, 1, "read");
        var s = Rig.Fold(Start(true), new ActIntended("s", act, ActClass.Door, Session.HandBack, "pass", Catch.Decided),
            new Entered("s", new(3, Entry.Message, "correction", From: RuntimeProtocol.Person))) with { State = SessionState.Acting };
        var result = new Stored(8, 1, default, new Message(RuntimeProtocol.Done, "s"));
        s = Machine.On(s, null, new Input.Published(act, new(7, result, null, null, null))).After(s);
        s = Machine.On(s, null, new Verb.Unsay(3)).After(s);
        s = Machine.On(s, null, new Input.FromRun(1, s.EndTurn("yielded"))).After(s);
        var closed = Assert.Single(Machine.On(s, null, new Input.Settled(1, new(), new("ok", 0))).Written.OfType<Closed>());
        Assert.True(closed.Reader!.HandedBack);
        Assert.Equal("pass", closed.Result);
    }

    [Fact]
    public void A_helper_keeps_its_submission_and_notice_through_the_last_clarification()
    {
        var act = new ActId(1, 1, "out");
        var s = Rig.Fold(Running, new ActIntended("s", act, ActClass.Door, Session.HandBack, "full answer", Catch.Decided),
            new Entered("s", new(3, Entry.Message, "clarify", From: RuntimeProtocol.Person)),
            new Entered("s", new(4, Entry.Message, "update", From: "service:work") { KeepsOpen = false }))
            with { Parent = new("p", act), State = SessionState.Acting };
        var result = new Stored(8, 1, default, new Message(RuntimeProtocol.Done, "s") { Text = RuntimeService.RecordedResult });
        var saved = Machine.On(s, null, new Input.Published(act, new(7, result, null, null, null)));
        Assert.Contains("pending", Assert.Single(saved.Then.OfType<Do.Result>()).Text);
        s = saved.After(s);
        foreach (var number in new[] { 3, 4 })
        {
            var step = Machine.On(s, null, new Input.FromRun(1, s.EndTurn("yielded")));
            Assert.Equal(number, Assert.Single(step.Then.OfType<Do.Turn>()).Input.N);
            s = step.After(s);
        }
        s = Session.Fold(s, new Entered("s", new(s.NextNumber, Entry.Said, "unchanged")));
        s = Machine.On(s, null, new Input.FromRun(1, s.EndTurn("yielded"))).After(s);
        var closed = Assert.Single(Machine.On(s, null, new Input.Settled(1, new(), new("ok", 0))).Written.OfType<Closed>());
        Assert.Contains("full answer", closed.Result);
        Assert.Contains("unchanged", closed.Result);
    }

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
        var message = new Entered("s", new(3, Entry.Message, "test", From: RuntimeProtocol.Person));
        var reply = new Entered("s", new(4, Entry.Said, "built"));
        var end = Running.EndTurn("yielded");
        var next = Rig.Fold(Running, message, reply, end, new TurnStarted("s", 1, 2, 3));
        Assert.Equal([1, 2, 4, 3], next.Assemble().Entries.Select(e => e.N));
        var offered = Session.Fold(Running, message with { Turn = 1 });
        Assert.Equal([1, 2], offered.Delivered);
        var missed = Rig.Fold(offered, reply, end, new Deferred("s", 3));
        Assert.Equal([1, 2, 4], missed.Delivered);
        Assert.Equal([3], missed.Waiting);
    }

    [Theory]
    [InlineData("deadline")]
    [InlineData("cut")]
    [InlineData("run")]
    [InlineData("session")]
    public void Only_a_late_acceptance_can_change_a_settled_offer(string close)
    {
        SessionFact end = close switch
        {
            "cut" => Running.EndTurn("cut"),
            "run" => new RunClosed("s", 1, "lost", RunCause.Lost),
            "session" => new Closed("s"),
            _ => new Unconfirmed("s", 3),
        };
        var offered = Session.Fold(Running, new Entered("s", new(3, Entry.Message, "once", From: RuntimeProtocol.Person), 1));
        SessionFact[] outcomes = [new Deferred("s", 3), new Taken("s", 3), new Unconfirmed("s", 3)];
        foreach (var first in outcomes.Prepend(null))
        {
            var settled = Session.Fold(first is null ? offered : Session.Fold(offered, first), end);
            Assert.Empty(settled.OpenOffers);
            foreach (var reply in outcomes)
            {
                var after = Session.Fold(settled, reply);
                var taken = first is Taken || first is not Deferred && reply is Taken;
                Assert.Equal(taken ? OfferOutcome.Taken : first is Deferred ? OfferOutcome.Deferred : OfferOutcome.Unconfirmed,
                    after.Offers[3].Outcome);
                Assert.Equal(taken ? [1, 2, 3] : [1, 2], after.Delivered);
                Assert.Empty(after.Covered); // Neither the seed nor the turn input was confirmed.
                Assert.Equal(first is Deferred && end is not Closed ? [3] : [], after.Waiting);
            }
        }
    }

    [Theory, ClassData(typeof(Both))]
    public void A_taken_steer_cannot_cover_an_unsent_door_result(bool late)
    {
        var act = new ActId(1, 1, "a");
        var ran = new Report.Ran(1, "p", null, "model", null);
        var work = Rig.Fold(Running, new ActIntended("s", act, ActClass.Door, "build", "", Catch.Decided),
            new TurnEnded("s", 1, 1, ran, "yielded"), new ActEnded("s", act, ActEnd.Done, new(3, Entry.ActResult, "built")),
            new Entered("s", new(4, Entry.Message, "next", From: RuntimeProtocol.Person)), new TurnStarted("s", 1, 2, 4),
            new Entered("s", new(5, Entry.Message, "extra", From: RuntimeProtocol.Person), 2));
        var end = new TurnEnded("s", 1, 2, ran with { Turn = 2 }, "yielded");
        var taken = new Taken("s", 5);
        var after = late ? Rig.Fold(work, end, taken) : Rig.Fold(work, taken, end);
        Assert.Equal(OfferOutcome.Taken, after.Offers[5].Outcome);
        Assert.Equal([1, 2, 3, 4, 5], after.Delivered);
        var budget = new WindowBudget(1, Seeding.Native, 80, 1, 256);
        Assert.Null(budget.Plan(after).Summary);
        Assert.Equal([1, 2], after.Covered);
        var reopened = Session.Fold(after, after.Runs[0] with { Run = 2, Seeded = true, Window = after.Assemble().Spans });
        Assert.Equal(after.Delivered, reopened.Covered);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(null)]
    public void A_late_receipt_follows_the_rewritten_input_or_appends_if_it_is_gone(int? replacement)
    {
        var after = Rig.Fold(Running, Running.EndTurn("yielded"), new Entered("s", new(3, Entry.Message, "next", From: RuntimeProtocol.Person)),
            new TurnStarted("s", 1, 2, 3), new Entered("s", new(4, Entry.Message, "extra", From: RuntimeProtocol.Person), 2),
            new Entered("s", new(5, Entry.Said, "reply")), new Entered("s", new(6, Entry.Summary, "short")),
            new Trimmed("s", 1, 2, "summary", new(0, 0, 0, null), [new(3, 3, replacement)]), new Taken("s", 4));
        Assert.Equal(replacement is null ? [1, 2, 5, 4] : [1, 2, 6, 4, 5], after.Delivered);
    }

    [Fact]
    public void Reverse_receipts_during_the_next_turn_keep_the_first_turn_in_seed_and_resume_order()
    {
        var work = Rig.Fold(Running, new Entered("s", new(3, Entry.Message, "first", From: RuntimeProtocol.Person), 1),
            new Entered("s", new(4, Entry.Message, "second", From: RuntimeProtocol.Person), 1), new Entered("s", new(5, Entry.Said, "reply")),
            new TurnEnded("s", 1, 1, new(1, "p", null, "model", null), "yielded"),
            new Entered("s", new(6, Entry.Message, "next", From: RuntimeProtocol.Person)), new TurnStarted("s", 1, 2, 6),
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
