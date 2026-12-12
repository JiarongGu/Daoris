using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class CoreTests
{
    static Message Note(long to, string subject = "task-1") => About(to, "note@1", subject);

    [Fact]
    public void A_message_about_one_consumer_is_read_by_it_alone_and_one_about_a_consumer_that_ended_is_refused_unread()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "hold@1"));
        b.Group("window", ["*"], watches: true);
        var sent = b.Send(a, Note(c));
        Assert.Equal((a, "allowed"), (b.All.Messages.Single(m => m.Seq == sent.Seq).From, b.Outcome(sent.Seq)));   // stamped from the handle, never from the message
        Assert.Equal([sent.Seq], b.Unread(c));
        Assert.Empty(b.Unread(a));
        Assert.DoesNotContain(sent.Seq, b.Waiting("window"));   // no group reads it, a watching one either
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }));
        Assert.Empty(b.Unread(c));   // what was about it went with it
        var late = b.Send(a, Note(c));
        Assert.Equal((Verdict.Unread, "unread"), (late.Verdict, b.Outcome(late.Seq)));
        Assert.Equal([Verdict.Unread, Verdict.Unread], new[] { About(c, "hold@1"), Note(c) with { Due = b.Now.AddMinutes(1) } }.Select(m => b.Send(a, m).Verdict));
        Assert.Empty(b.Asks);   // refused before it could be held or wait as a timer
        Assert.Equal(Verdict.Unread, b.Send(a, Note(c + 100)).Verdict);   // never issued
    }

    [Fact]
    public void A_misshapen_message_is_recorded_and_goes_nowhere()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        b.Group("all", ["*"], limit: 100);
        Assert.Equal(Verdict.Denied, b.Send(a, About(b.Tester, Kinds.Ask)).Verdict);   // the kernel's kinds are the kernel's
        Assert.Equal(Verdict.Denied, b.Send(a, Broadcast("kernel.opened")).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Request = true }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Kind = "note@*" }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.Withdraw, new { seq = 1 }) with { About = a }).Verdict);   // a verb is about no one
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Request = true, Deadline = b.Now.AddMinutes(1), Due = b.Now.AddMinutes(5) }).Verdict);
        Assert.Equal(6, b.All.Messages.Count(m => m.From == a));
        Assert.Empty(b.S.Lanes.Values.SelectMany(l => l.Values));   // nothing waits in any reading
    }

    [Fact]
    public void A_send_with_a_key_already_used_is_the_first_send()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var first = b.Send(a, Note(c) with { Key = "k1" });
        Assert.Equal(first, b.Send(a, Note(c) with { Key = "k1" }));
        Assert.Single(b.All.Messages, m => m.Message.Key == "k1");
    }

    [Fact]
    public void Nothing_allowing_holds_the_message_and_asks_through_gate_ask_and_once_releases_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        Assert.Equal(Verdict.Held, sent.Verdict);
        Assert.Empty(b.Unread(c));
        var ask = b.Asks.Single();
        Assert.Equal(((long?)null, (long?)sent.Seq), (ask.Message.About, ask.Message.Re));   // a broadcast, re the held message
        Assert.Contains(ask.Seq, b.Waiting("asks"));
        Assert.Equal(Verdict.Delivered, b.Answer(b.Tester, ask.Seq, "once").Verdict);
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Contains(sent.Seq, b.Unread(c));
        Assert.Single(b.Told(a, Kinds.Released));
        Assert.Empty(b.S.Conditions.All);   // once grants nothing beyond this act
        Assert.Equal(Verdict.Held, b.Send(a, Note(c)).Verdict);
    }

    [Fact]
    public void Always_grants_exactly_the_act_shown()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always");
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Equal(Verdict.Delivered, b.Send(a, Note(c)).Verdict);
        Assert.Equal(Verdict.Held, b.Send(a, Note(c, "task-2")).Verdict);
        Assert.Equal(Verdict.Held, b.Send(a, Note(a)).Verdict);   // about another consumer: another act
    }

    [Fact]
    public void Refuse_ends_the_held_message_and_tells_its_sender()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Answer(b.Tester, b.Asks.Single().Seq, "refuse");
        Assert.Equal("refused", b.Outcome(sent.Seq));
        Assert.Empty(b.Unread(c));
        Assert.Single(b.Told(a, Kinds.Refused));
    }

    [Fact]
    public void One_ask_lists_every_rule_and_level_asked_and_its_always_grants_each()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Ask, "note@1"), Rule(Effect.Ask, "note@1", new Test("msg.subject", Op.Eq, Value.Of("task-1"))));
        var sent = b.Send(a, Note(c));
        var ask = b.Asks.Single();
        var rules = b.S.Conditions.All.Where(r => r.Effect == Effect.Ask).Select(r => r.Id).ToList();
        Assert.Equal([$"{rules[0]}@{a}", $"{rules[1]}@{a}", $"@{a}"], Asked(ask));   // both rules where they stood, and the level nothing allowed
        Assert.Throws<InvalidOperationException>(() => b.Take(c, ask.Seq));   // read by the group that reads gate.ask: not c's to answer
        var taken = b.Take(b.Tester, ask.Seq);
        b.Ack(b.Tester, taken, Said("always"));
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Equal(Verdict.Denied, b.Ack(b.Tester, taken, Said("once")).Verdict);   // its take ended with its answer
        Assert.Equal(Verdict.Delivered, b.Send(a, Note(c)).Verdict);   // each rule and the lacking level granted, for exactly this act
    }

    [Fact]
    public void A_rule_approved_at_one_level_is_asked_again_where_it_newly_stands_at_another()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1", new Test("consumer.flag", Op.Eq, Value.Of("x"))));
        var parent = b.Start();
        var helper = b.Start(from: parent);
        b.SetAttrs(helper, new { flag = "x" });
        var sent = b.Send(helper, Note(parent)).Seq;
        b.SetAttrs(parent, new { flag = "x" });   // the rule now stands at the parent's level too
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        Assert.Equal("held", b.Outcome(sent));
        Assert.Equal([$"{b.S.Conditions.All.Single(r => r.Effect == Effect.Ask).Id}@{parent}"], Asked(b.Asks.Last()));   // only what was not approved
    }

    [Fact]
    public void A_call_on_an_open_ends_with_the_id_it_issued_whether_carried_out_at_once_or_released_by_its_ask()
    {
        var b = new Bench();
        var a = b.Start();
        var now = b.Step(new Command.Send(b.Tester, Verb(Kinds.ConsumerOpen, new { }), Call: true));
        Assert.Equal(now.Sent!.Made, now.Answered!.Made);
        var held = b.Step(new Command.Send(a, Verb(Kinds.ConsumerOpen, new { }), Call: true)).Sent!.Seq;
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        Assert.Equal(a, b.S.Consumers[b.All.Answers.Single(x => x.Seq == held).Made!.Value].Parent);   // the one its release made, for its caller to attach
    }

    [Fact]
    public void A_release_is_judged_again_under_the_conditions_now()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Register(b.Tester, "later", Rule(Effect.Deny, "note@1"));
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        Assert.Equal("denied", b.Outcome(sent.Seq));
        Assert.Empty(b.Unread(c));
    }

    [Fact]
    public void The_answer_is_the_takers_acknowledgement_and_ends_its_request_once()
    {
        var b = new Bench();
        var (a, c, other) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        Message Act(string subject) => Note(c, subject) with { Request = true, Deadline = b.Now.AddMinutes(5) };
        var (ask, withdrawn) = (b.Send(a, Act("task-1")).Seq, b.Send(a, Act("task-2")).Seq);
        var (taken, cut) = (b.Take(c, ask), b.Take(c, withdrawn));
        Assert.Equal(Verdict.Denied, b.Ack(other, taken, Done()).Verdict);   // not its take
        Assert.Equal(Verdict.Denied, b.Ack(c, taken).Verdict);   // a request taken is acknowledged with its answer
        Assert.Equal(Verdict.Denied, b.Ack(c, taken, Done() with { About = other }).Verdict);   // an answer names no one
        var answer = b.Ack(c, taken, Done());
        Assert.Equal(("finished", (long?)a, (long?)ask), (b.Outcome(ask), b.All.Messages.Single(m => m.Seq == answer.Seq).Message.About,
            b.All.Messages.Single(m => m.Seq == answer.Seq).Message.Re));   // the kernel made it about the request's maker, re the request
        Assert.Contains(answer.Seq, b.Unread(a));
        Assert.Equal(Verdict.Denied, b.Ack(c, taken, Done()).Verdict);   // once: the take ended with it
        Assert.Single(b.All.Decisions, d => d.Seq == ask && d.Outcome == "finished");

        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        Assert.Equal("late", b.Outcome(b.Ack(c, cut, Done()).Seq));   // its request ended first
        Assert.Empty(b.S.Takes);
    }

    [Fact]
    public void A_late_acknowledgement_of_an_earlier_take_changes_nothing()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var (note, act) = (b.Send(a, Note(c)).Seq, b.Send(a, Note(c, "task-2") with { Request = true, Deadline = b.Now.AddHours(2) }).Seq);
        long[] earlier = [b.Take(c, note), b.Take(c, act)];
        foreach (var receipt in earlier) b.Step(new Command.GiveBack(c, receipt, b.Now));
        long[] later = [b.Take(c, note), b.Take(c, act)];
        var before = (b.All.Messages.Count, b.All.Decisions.Count, b.All.Rows.Count);
        foreach (var receipt in earlier)
        {
            Assert.Equal(Verdict.Denied, b.Ack(c, receipt, receipt == earlier[1] ? Done() : null).Verdict);
            b.Step(new Command.GiveBack(c, receipt, b.Now));
            b.Step(new Command.Renew(c, receipt));
        }
        Assert.Equal(Verdict.Denied, b.Ack(a, later[0]).Verdict);   // nor is another's take its to end
        Assert.Equal(before, (b.All.Messages.Count, b.All.Decisions.Count, b.All.Rows.Count));
        Assert.Equal(later.Order(), b.S.Takes.Keys.Order());
        Assert.Equal((true, Verdict.Delivered), (b.S.Requests[act].Taken, b.Ack(c, later[1], Done()).Verdict));
    }

    [Fact]
    public void A_take_whose_lease_lapses_unrenewed_is_interrupted_and_a_renewed_one_is_not_and_a_groups_take_holds_the_groups_lease()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Group("quick", ["work.*"], lease: FakeClock.Lease / 4);
        b.Join("quick", c);
        long Act(string subject) => b.Send(a, Note(c, subject) with { Request = true, Deadline = b.Now.AddHours(2) }).Seq;
        var (lapsed, renewed, note) = (Act("task-1"), Act("task-2"), b.Send(a, Note(c, "task-3")).Seq);
        var kept = new[] { lapsed, renewed, note }.Select(seq => b.Take(c, seq)).ToList()[1];
        var work = b.Send(a, Broadcast("work.run@1") with { Request = true, Deadline = b.Now.AddHours(2) }).Seq;
        b.Take(c, work);
        b.Pass(FakeClock.Lease / 4);
        Assert.Equal(("interrupted", "started"), (b.Outcome(work), b.Outcome(lapsed)));   // the group's lease, not the open's
        b.Pass(FakeClock.Lease / 4);
        b.Step(new Command.Renew(c, kept));
        b.Pass(FakeClock.Lease / 2);
        Assert.Equal(("interrupted", "started"), (b.Outcome(lapsed), b.Outcome(renewed)));
        Assert.Equal([work, lapsed], b.Told(a, Kinds.Interrupted).Select(m => m.Message.Re!.Value));   // its maker reads it
        Assert.Equal(("interrupted", null), (b.Outcome(note), b.Read(c)));   // a message that is no request too, never read again

        long[] late = [Act("task-4"), Act("task-5"), Act("task-6")];
        var taken = late.Select(seq => b.Take(c, seq)).ToList();
        b.Now += FakeClock.Lease;   // no tick yet: what reaches each take first finds it lapsed, and neither answers it, renews it nor gives it back
        Command[] first = [new Command.Ack(c, taken[0], Done()), new Command.Renew(c, taken[1]), new Command.GiveBack(c, taken[2], b.Now)];
        Assert.All(first, command => Assert.Equal(Verdict.Denied, b.Step(command).Sent!.Verdict));
        Assert.All(late, seq => Assert.Equal("interrupted", b.Outcome(seq)));
    }

    [Fact]
    public void A_request_given_back_is_untaken_read_again_and_past_its_deadline_times_out()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var seq = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
        b.Step(new Command.GiveBack(c, b.Take(c, seq), b.Now));
        Assert.Equal(b.Now.AddMinutes(5), b.S.NextDue(b.Now));   // untaken: its take-by time holds again
        var again = b.Take(c, seq);
        Assert.Equal(["allowed", "started", "given_back", "started"], b.All.Decisions.Where(d => d.Seq == seq).Select(d => d.Outcome));
        b.Step(new Command.GiveBack(c, again, b.Now));
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(seq, b.Told(a, Kinds.TimedOut).Single().Message.Re);
        Assert.Empty(b.S.Requests);
    }

    [Fact]
    public void A_request_taken_by_a_consumer_that_ends_is_interrupted_whether_about_it_or_from_a_group()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Group("reviewers", ["note@*"]);
        b.Join("reviewers", c);
        long Taken(Message m)
        {
            var seq = b.Send(a, m with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            b.Take(c, seq);
            return seq;
        }
        var (own, bound) = (Taken(Note(c)), Taken(Broadcast("note@1")));
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }));
        Assert.Empty(b.S.Requests);
        Assert.Equal([own, bound], b.Told(a, Kinds.Interrupted).Select(m => m.Message.Re!.Value));   // its act may have started: never ended for another
        Assert.Equal(["interrupted", "interrupted"], new[] { own, bound }.Select(b.Outcome));
    }

    [Fact]
    public void Expiry_comes_first_a_request_past_its_deadline_that_no_one_took_ends_timed_out_at_whichever_door_reaches_it()
    {
        static Func<Bench, long, Message> Asked(string kind, int due = 0) => (b, c) =>
            About(c, kind) with { Request = true, Deadline = b.Now.AddMinutes(5), Due = due > 0 ? b.Now.AddMinutes(due) : null };
        Func<Bench, long, Message> held = (_, c) => About(c, "ask@1"), unallowed = (_, c) => About(c, "hold@1"),
            public_ = (b, _) => Broadcast("note@1") with { Request = true, Due = b.Now.AddMinutes(1), Deadline = b.Now.AddMinutes(5) };
        Action<Bench, long, long, long> withdraw = (b, a, _, seq) => b.Send(a, Verb(Kinds.Withdraw, new { seq })), tick = (b, _, _, _) => b.Step(new Command.Tick());
        var five = TimeSpan.FromMinutes(5);
        (Func<Bench, long, Message> Sent, TimeSpan Wait, Action<Bench, long, long, long> Door)[] doors =   // a door is handed the bench, the asker, the reader, the seq
        [
            (Asked("note@1"), five, withdraw), (Asked("hold@1"), five, withdraw), (Asked("note@1", due: 1), five, withdraw),   // open, held, a timer
            (Asked("note@1"), five, (b, _, c, _) => Assert.Null(b.Read(c))),   // its read: never taken
            (Asked("hold@1"), five, tick),   // its ask closes with it, long before its own wait
            (held, five, tick),   // a held message's ask nobody takes
            (held, five, (b, _, _, _) => Assert.Null(b.Read(b.Tester))),   // its ask, the tester's to read, ends at the read, and nothing is taken
            (unallowed, Core.AskWait, tick),   // the ask for want of an allow, at the wait an ask has where its rules give none
            (public_, five, (b, a, c, seq) =>   // a late tick: never given a read position, which its group would take
            {
                tick(b, a, c, seq);
                Assert.Equal(["scheduled", "timed_out"], b.All.Decisions.Where(d => d.Seq == seq).Select(d => d.Outcome));
            }),
        ];
        foreach (var (sent, wait, door) in doors)   // each on a bench of its own, asserted once its door is passed, so no tick but its own door reaches it
        {
            var b = new Bench();
            var (a, c) = (b.Start(), b.Start());
            b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Allow, Kinds.Withdraw), Rule(Effect.Ask, "ask@1") with { AskFor = five });
            b.Group("workers", ["note@*"]);
            b.Join("workers", c);
            var seq = b.Send(a, sent(b, c)).Seq;
            b.Now += wait;
            door(b, a, c, seq);
            Assert.Equal(Kinds.TimedOut, b.All.Messages.Single(m => m.Message.Re == seq && m.Message.About == a).Message.Kind);
            Assert.Empty(b.S.Requests);
        }
    }

    [Fact]
    public void A_timer_waits_for_its_time_and_is_judged_again_when_it_fires()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var timer = b.Send(a, Note(c) with { Due = b.Now.AddMinutes(10) });
        var stopped = b.Send(a, Note(c, "task-2") with { Due = b.Now.AddMinutes(10) });
        Assert.Equal(Verdict.Scheduled, timer.Verdict);
        Assert.Equal(b.Now.AddMinutes(10), b.S.NextDue(b.Now));
        b.Register(b.Tester, "later", Rule(Effect.Deny, "note@1", new Test("msg.subject", Op.Eq, Value.Of("task-2"))));
        b.Pass(TimeSpan.FromMinutes(9));
        Assert.Empty(b.Unread(c));
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("fired", b.Outcome(timer.Seq));
        Assert.Equal("denied", b.Outcome(stopped.Seq));
        Assert.Equal(new[] { timer.Seq }, b.Unread(c));
    }

    [Fact]
    public void A_helper_is_its_starters_child_and_ends_with_it_each_end_broadcast_and_no_parent_told()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConsumerOpen));
        var helper = b.Start(from: a);
        Assert.Equal(a, b.S.Consumers[helper].Parent);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a, reason = "done" }));
        Assert.NotNull(b.S.Consumers[helper].Ended);
        Assert.Equal([((double)helper, "done", (long?)null), (a, "done", null)], b.All.Messages.Where(m => m.Message.Kind == Kinds.ConsumerEnded)
            .Select(m => ((m.Message.Attrs["consumer"] as Value.Number)!.V, (m.Message.Attrs["reason"] as Value.Text)!.V, m.Message.About)));
        Assert.DoesNotContain(b.All.Messages, m => m.Message.Kind == Kinds.Ended);
        Assert.Equal(Verdict.Denied, b.Send(helper, Note(a)).Verdict);   // an ended consumer sends nothing
    }

    [Fact]
    public void A_run_ends_every_consumer_of_the_last_and_makes_the_charters_afresh_in_its_order_with_new_ids()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (last, agent) = (b.Tester, b.Start());
        var helper = b.Start(from: agent);
        b.Send(helper, Note(agent) with { Request = true, Deadline = b.Now.AddHours(1) });
        var open = b.Reopen(Bench.Charter with { Members = [.. Bench.Charter.Members, Attrs.None.With("role", "hal")] });
        Assert.All(new[] { last, agent, helper }, id => Assert.NotNull(b.S.Consumers[id].Ended));
        Assert.Equal(["tester", "hal"], b.S.Members.Select(id => (b.S.Consumers[id].Attrs["role"] as Value.Text)?.V));   // made in the charter's order
        Assert.All(b.S.Members, id => Assert.True(id > helper));   // each made again, its id never one used before
        Assert.Empty(b.S.Requests);   // what the last run asked ended with it
        Assert.DoesNotContain(open.Messages, m => m.Message.Kind == Kinds.ConsumerEnded);   // kernel.opened marks their end
    }

    [Fact]
    public void A_stored_rule_ends_with_its_setter_so_none_of_the_last_runs_is_in_force_after_a_reopen()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Ask, "ask@1"));
        b.Register(a, "mine", Rule(Effect.Deny, "note@1"));
        b.Register(c, "mine", Rule(Effect.Deny, "deny@1"));
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        Assert.DoesNotContain(b.S.Conditions.All, r => r.SetBy == a);   // its deny ended with it
        b.Reopen();
        Assert.Empty(b.S.Conditions.All);   // no allow, no deny, no ask of the last run's
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        Assert.Empty(State.From(store.Load()).Conditions.All);   // nor in the record the next open reads
    }

    [Fact]
    public void A_setter_replaces_its_own_set_and_a_charter_consumer_is_not_ended()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Allow, Kinds.ConsumerEnd));
        Assert.Equal(Verdict.Delivered, b.Register(a, "mine", Rule(Effect.Deny, "note@1")).Verdict);
        b.Register(a, "mine", Rule(Effect.Ask, "note@1"));
        Assert.Equal(new[] { Effect.Allow, Effect.Allow, Effect.Ask }, b.S.Conditions.All.Select(c => c.Effect));
        Assert.Equal(a, b.S.Conditions.All.Last().SetBy);
        Assert.Contains("charter", b.Send(a, Verb(Kinds.ConsumerEnd, new { consumer = b.Tester })).Reason);
    }

    [Fact]
    public void Always_may_carry_the_rule_to_keep_and_it_counts_as_far_as_the_answerer_holds()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.SetAttrs(a, new { roles = new[] { "builder" } });
        b.Send(a, Note(c));
        var builders = Rule(Effect.Allow, "note@1", new Test("consumer.roles", Op.Has, Value.Of("builder")));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always", builders);
        Assert.Equal((b.Tester, Effect.Allow), (b.S.Conditions.All.Single().SetBy!.Value, b.S.Conditions.All.Single().Effect));
        Assert.Equal(Verdict.Delivered, b.Send(a, Note(c, "task-2")).Verdict);   // the role's rule, not one act
        Assert.Equal(Verdict.Held, b.Send(c, Note(a)).Verdict);                 // c is no builder
    }

    [Fact]
    public void An_act_taken_and_not_finished_is_interrupted_at_the_next_open_and_never_run_again()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var taken = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddHours(1) });
        b.Take(c, taken.Seq);
        Assert.Equal("started", b.Outcome(taken.Seq));
        var open = b.Reopen();   // the kernel stopped and opened again
        Assert.Equal([(Kinds.Opened, null, null), (Kinds.Interrupted, (long?)a, (long?)taken.Seq)],
            open.Messages.Take(2).Select(m => (m.Message.Kind, m.Message.About, m.Message.Re)));   // where this run began, before what it interrupted
        Assert.Equal([("allowed", 0), ("allowed", 0)], b.All.Messages.Where(m => m.Message.Kind == Kinds.Opened)
            .Select(m => (b.Outcome(m.Seq), b.All.Decisions.Last(d => d.Seq == m.Seq).By.Length)));   // every open's, judged by no rule
        Assert.Equal("interrupted", b.Outcome(taken.Seq));
    }

    [Fact]
    public void A_helper_chain_is_bounded_so_every_ancestor_is_judged()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, Kinds.ConsumerOpen), Rule(Effect.Allow, "note@1"),
            Rule(Effect.Deny, "note@1", new Test("consumer.team", Op.Eq, Value.Of("red"))));
        var top = b.Start();
        b.SetAttrs(top, new { team = "red" });
        var deepest = top;
        for (var i = 0; i < 40; i++)
        {
            var made = b.Send(deepest, Verb(Kinds.ConsumerOpen, new { }));
            if (made.Verdict != Verdict.Delivered) break;
            deepest = made.Made!.Value;
        }
        Assert.Equal(Verdict.Denied, b.Send(deepest, Note(top)).Verdict);   // the red ancestor's deny reaches the deepest helper
    }

    [Fact]
    public void What_a_sender_writes_never_throws_out_of_the_core()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Attrs = Attrs.None.With("size", double.NaN) }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Body = null! }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.ConsumerOpen, new { attrs = new { flag = true } })).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.ConsumerAttrs, new { consumer = a, attrs = new { size = new { nested = 1 } } })).Verdict);
    }

    [Fact]
    public void A_timer_released_by_an_answer_is_not_asked_about_again_when_it_fires()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var timer = b.Send(a, Note(c) with { Due = b.Now.AddMinutes(10) });
        Assert.Equal(Verdict.Held, timer.Verdict);
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        b.Pass(TimeSpan.FromMinutes(10));
        Assert.Equal("fired", b.Outcome(timer.Seq));
        Assert.Single(b.Asks);
    }

    [Fact]
    public void A_sender_withdraws_what_it_left_waiting()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.Withdraw));
        var held = b.Send(a, Note(c));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = held.Seq }));
        Assert.Equal("cancelled", b.Outcome(held.Seq));
        Assert.Equal(held.Seq, b.Told(a, Kinds.Ended).Single().Message.Re);   // its sender told, as a call learns its end
        Assert.Empty(b.S.Requests);
        Assert.Equal(Verdict.Denied, b.Send(c, Verb(Kinds.Withdraw, new { seq = held.Seq })).Verdict);
        var later = b.S.LastSeq + 2;   // a timer due with the one withdrawing it, and stepped after it
        b.Send(a, Verb(Kinds.Withdraw, new { seq = later }) with { Due = b.Now.AddMinutes(1) });
        Assert.Equal(later, b.Send(a, Verb(Kinds.Withdraw, new { seq = held.Seq }) with { Due = b.Now.AddMinutes(1) }).Seq);
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("cancelled", b.Outcome(later));
        Assert.Single(b.Told(a, Kinds.Ended), m => m.Message.Re == later);
    }

    [Fact]
    public void A_timer_or_a_held_message_that_cannot_go_when_its_time_comes_is_told_to_its_sender()
    {
        var b = new Bench();
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Register(b.Tester, "open", Rule(Effect.Allow, "note@1"), Rule(Effect.Allow, "ping@1"));
        var denied = b.Send(a, Note(c) with { Due = b.Now.AddMinutes(1) }).Seq;
        var lost = b.Send(a, About(d, "ping@1", "t") with { Due = b.Now.AddMinutes(1) }).Seq;
        var held = b.Send(a, About(d, "hold@1", "t")).Seq;
        b.Register(b.Tester, "closed", Rule(Effect.Deny, "note@1"));
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = d }));
        foreach (var ask in b.Asks.ToList()) b.Answer(b.Tester, ask.Seq, "once");
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.All(new[] { denied, lost, held }, seq => Assert.Single(b.Told(a, Kinds.Refused), m => m.Message.Re == seq));
    }

    [Fact]
    public void A_taken_request_ends_only_by_its_answer_its_withdrawal_its_makers_end_or_an_interruption_and_one_ended_unanswered_is_told_to_its_taker()
    {
        var b = new Bench();
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Group("reviewers", ["review@*"]);
        b.Join("reviewers", c);
        long Ask(Message m, long? by = null)
        {
            var seq = b.Send(a, m with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            if (by is { } p) b.Take(p, seq);
            return seq;
        }
        string Told(long seq) => string.Join(", ", b.All.Messages.Where(m => m.Message.Re == seq).Select(m => $"{m.Message.About} {m.Message.Kind}"));

        var (untaken, pastDeadline, own, grouped, answered) = (Ask(Note(d)), Ask(Note(c), c), Ask(Note(a), a), Ask(Broadcast("review@1"), c), Ask(Note(c), c));
        b.Pass(TimeSpan.FromMinutes(5));   // only the untaken one ends: the taken ones end by their answer, or with their asker below
        b.Reply(c, answered);
        var (withdrawn, ownWithdrawn) = (Ask(Note(c), c), Ask(Note(a), a));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = ownWithdrawn }));   // an asker that took its own request is its taker too
        var orphaned = Ask(Note(c), c);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        var (timedOut, ended, told, announced) = ($"{a} {Kinds.TimedOut}", $"{c} {Kinds.Ended}", $"{a} {Kinds.Ended}", $" {Kinds.Interrupted}");
        Assert.Equal([timedOut, ended, announced, ended, $"{a} done@1", $"{ended}, {told}", $"{told}, {told}", ended],   // an ended consumer is told nothing
            new[] { untaken, pastDeadline, own, grouped, answered, withdrawn, ownWithdrawn, orphaned }.Select(Told));   // a withdrawal is told to its sender too
        Assert.Equal("finished", b.Outcome(answered));
    }
}
