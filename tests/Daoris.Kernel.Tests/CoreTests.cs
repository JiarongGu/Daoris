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
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "hold@1") with { Holder = "asks" });
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.Tester, observes = new { kind = "*" } }));
        var sent = b.Send(a, Note(c));
        Assert.Equal((a, "allowed"), (b.All.Messages.Single(m => m.Seq == sent.Seq).From, b.Outcome(sent.Seq)));   // stamped from the handle, never from the message
        Assert.Equal([sent.Seq], b.Unread(c));
        Assert.Empty(b.Unread(a));   // no observer reads it either
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }));
        Assert.Empty(b.Unread(c));   // what was about it went with it
        var late = b.Send(a, Note(c));
        Assert.Equal((Verdict.Unread, "unread"), (late.Verdict, b.Outcome(late.Seq)));
        Assert.Equal([Verdict.Unread, Verdict.Unread], new[] { About(c, "hold@1"), Note(c) with { Due = b.Now.AddMinutes(1) } }.Select(m => b.Send(a, m).Verdict));
        Assert.Empty(b.Asks);   // refused before it could be held or wait as a timer
        Assert.Equal(Verdict.Unread, b.Send(a, Note(c + 100)).Verdict);   // never issued
        Assert.Equal(Verdict.Unread, b.Send(a, new Message("note@1", "nobody", "s")).Verdict);
    }

    [Fact]
    public void A_misshapen_message_is_recorded_and_goes_nowhere()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(Verdict.Denied, b.Send(a, About(b.Tester, Kinds.Ask)).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Request = true }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Kind = "note@*" }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("note@*", "asks", "s")).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { To = "team" }).Verdict);   // an address or a consumer, never both
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("note@1", null, "s")).Verdict);   // nor neither
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Request = true, Deadline = b.Now.AddMinutes(1), Due = b.Now.AddMinutes(5) }).Verdict);
        Assert.Equal(7, b.All.Messages.Count(m => m.From == a));
        Assert.Equal((0, 0), (b.S.Unread.Count, b.S.Pending.Count));   // nothing owed, about a consumer or at an address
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
    public void Nothing_allowing_holds_the_message_and_asks_the_fallback_and_once_releases_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        Assert.Equal(Verdict.Held, sent.Verdict);
        Assert.Empty(b.Unread(c));
        var ask = b.Asks.Single();
        Assert.Contains(ask.Seq, b.Owed("asks"));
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
    public void Every_holder_is_asked_and_each_must_allow()
    {
        var b = new Bench();
        var (a, c, reviewer) = (b.Start(), b.Start(), b.Start());
        b.Bind("reviewers", reviewer);
        b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Ask, "note@1") with { Holder = "reviewers" }, Rule(Effect.Ask, "note@1") with { Holder = "asks" });
        var sent = b.Send(a, Note(c));
        Assert.Equal(Verdict.Held, sent.Verdict);
        var asks = b.All.Messages.Where(m => m.Message.Kind == Kinds.Ask).ToList();
        Assert.Equal(new[] { "reviewers", "asks" }, asks.Select(m => m.Message.To));
        Assert.Throws<InvalidOperationException>(() => b.Take(c, asks[0].Seq));   // not c's to read, so not c's to answer
        var first = b.Take(reviewer, asks[0].Seq);
        b.Ack(reviewer, first, Said("once"));
        Assert.Equal("held", b.Outcome(sent.Seq));
        b.Answer(b.Tester, asks[1].Seq, "once");
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Equal(Verdict.Denied, b.Ack(reviewer, first, Said("once")).Verdict);   // its take ended with its answer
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
        var before = (b.All.Messages.Count, b.All.Decisions.Count, b.All.Pending.Count, b.All.Done.Count);
        foreach (var receipt in earlier)
        {
            Assert.Equal(Verdict.Denied, b.Ack(c, receipt, receipt == earlier[1] ? Done() : null).Verdict);
            b.Step(new Command.GiveBack(c, receipt, b.Now));
            b.Step(new Command.Renew(c, receipt));
        }
        Assert.Equal(Verdict.Denied, b.Ack(a, later[0]).Verdict);   // nor is another's take its to end
        Assert.Equal(before, (b.All.Messages.Count, b.All.Decisions.Count, b.All.Pending.Count, b.All.Done.Count));
        Assert.Equal(later.Order(), b.S.Takes.Keys.Order());
        Assert.Equal((c, Verdict.Delivered), (b.S.Requests[act].TakenBy!.Value, b.Ack(c, later[1], Done()).Verdict));
    }

    [Fact]
    public void A_take_whose_lease_lapses_unrenewed_is_interrupted_and_a_renewed_one_is_not()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        long Act(string subject) => b.Send(a, Note(c, subject) with { Request = true, Deadline = b.Now.AddHours(2) }).Seq;
        var (lapsed, renewed, note) = (Act("task-1"), Act("task-2"), b.Send(a, Note(c, "task-3")).Seq);
        var kept = new[] { lapsed, renewed, note }.Select(seq => b.Take(c, seq)).ToList()[1];
        b.Pass(FakeClock.Lease / 2);
        b.Step(new Command.Renew(c, kept));
        b.Pass(FakeClock.Lease / 2);
        Assert.Equal(("interrupted", "started"), (b.Outcome(lapsed), b.Outcome(renewed)));
        Assert.Equal(lapsed, b.Told(a, Kinds.Interrupted).Single().Message.Re);   // its maker reads it
        Assert.Equal((note, 2), (b.Read(c)!.Seq, b.S.Takes.Values.Single(t => t.Seq == note).Attempt));   // a message that is no request is read again

        long[] late = [Act("task-4"), Act("task-5"), Act("task-6")];
        var taken = late.Select(seq => b.Take(c, seq)).ToList();
        b.Now += FakeClock.Lease;   // no tick yet: what reaches each take first finds it lapsed, and neither answers it, renews it nor gives it back
        Command[] first = [new Command.Ack(c, taken[0], Done()), new Command.Renew(c, taken[1]), new Command.GiveBack(c, taken[2], b.Now)];
        Assert.All(first, command => Assert.Equal(Verdict.Denied, b.Step(command).Sent!.Verdict));
        Assert.All(late, seq => Assert.Equal("interrupted", b.Outcome(seq)));
    }

    [Fact]
    public void A_request_untaken_at_its_deadline_ends_and_its_reader_skips_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var ask = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) });
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(ask.Seq, b.Told(a, Kinds.TimedOut).Single().Message.Re);
        Assert.Empty(b.Unread(c));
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
    public void A_request_taken_by_a_consumer_that_ends_is_interrupted_whether_about_it_or_at_an_address_bound_to_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Bind("reviewers", c);
        long Taken(Message m)
        {
            var seq = b.Send(a, m with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            b.Take(c, seq);
            return seq;
        }
        var (own, bound) = (Taken(Note(c)), Taken(new Message("note@1", "reviewers", "task-1")));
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
            caught = (b, _) => new("note@1", "tool.edit", "task-1") { Request = true, Due = b.Now.AddMinutes(1), Deadline = b.Now.AddMinutes(5) };
        Action<Bench, long, long, long> withdraw = (b, a, _, seq) => b.Send(a, Verb(Kinds.Withdraw, new { seq })), tick = (b, _, _, _) => b.Step(new Command.Tick());
        var five = TimeSpan.FromMinutes(5);
        (Func<Bench, long, Message> Sent, TimeSpan Wait, Action<Bench, long, long, long> Door)[] doors =   // a door is handed the bench, the asker, the reader, the seq
        [
            (Asked("note@1"), five, withdraw), (Asked("hold@1"), five, withdraw), (Asked("note@1", due: 1), five, withdraw),   // open, held, a timer
            (Asked("note@1"), five, (b, _, c, _) => Assert.Null(b.Read(c))),   // its read: never taken
            (Asked("hold@1"), five, tick),   // its asks close with it, long before their own wait
            (held, five, tick),   // a held message's asks nobody takes
            (held, five, (b, _, _, _) => Assert.Null(b.Read(b.Tester))),   // its two asks, both the tester's to read: the one the first's end closed is skipped
            (unallowed, Core.AskWait, tick),   // the fallback's ask, at the wait an ask has where its rules give none
            (caught, five, (b, a, c, seq) =>   // a late tick: never caught by the sink and taken
            {
                tick(b, a, c, seq);
                Assert.Equal(["scheduled", "timed_out"], b.All.Decisions.Where(d => d.Seq == seq).Select(d => d.Outcome));
            }),
        ];
        foreach (var (sent, wait, door) in doors)   // each on a bench of its own, asserted once its door is passed, so no tick but its own door reaches it
        {
            var b = new Bench();
            var (a, c) = (b.Start(), b.Start());
            b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Allow, Kinds.Withdraw), Rule(Effect.Ask, "ask@1") with { Holder = "asks", AskFor = five },
                Rule(Effect.Ask, "ask@1") with { Holder = "reviewers", AskFor = five });
            b.Bind("reviewers", b.Tester);
            b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "tool.edit", holder = c, sink = true }));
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
        b.Register(b.Tester, "later", Rule(Effect.Deny, "note@1", "*", new Test("msg.subject", Op.Eq, Value.Of("task-2"))));
        b.Pass(TimeSpan.FromMinutes(9));
        Assert.Empty(b.Unread(c));
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("fired", b.Outcome(timer.Seq));
        Assert.Equal("denied", b.Outcome(stopped.Seq));
        Assert.Equal(new[] { timer.Seq }, b.Unread(c));
    }

    [Fact]
    public void A_reader_acknowledges_what_it_takes_and_says_when_what_it_gives_back_is_read_again()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var sent = b.Send(a, Note(c));
        Assert.Null(b.Read(a));   // not about a
        b.Step(new Command.GiveBack(c, b.Take(c, sent.Seq), b.Now.AddMinutes(3)));
        Assert.Null(b.Read(c));
        b.Now += TimeSpan.FromMinutes(3);
        var again = b.Read(c)!;
        Assert.Equal((sent.Seq, 2), (again.Seq, again.Attempt));
        b.Ack(c, again.Receipt);
        Assert.Empty(b.Unread(c));
    }

    [Fact]
    public void A_helper_is_its_starters_child_and_ends_with_it_each_end_noted_and_no_parent_told()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConsumerOpen));
        var helper = b.Start(from: a);
        Assert.Equal(a, b.S.Consumers[helper].Parent);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a, reason = "done" }));
        Assert.NotNull(b.S.Consumers[helper].Ended);
        Assert.Equal([((double)helper, "done", "noted"), (a, "done", "noted")], b.At(Kinds.Record, Kinds.ConsumerEnded)
            .Select(m => ((m.Message.Attrs["consumer"] as Value.Number)!.V, (m.Message.Attrs["reason"] as Value.Text)!.V, b.Outcome(m.Seq))));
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
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Ask, "ask@1") with { Holder = "asks" });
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
    public void What_waits_at_an_address_goes_to_whoever_it_is_bound_to_next()
    {
        var b = new Bench();
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        b.Bind("reviewers", c);
        var sent = b.Send(a, new Message("note@1", "reviewers", "task-1"));
        Assert.Contains(sent.Seq, b.Owed("reviewers"));
        Assert.True(b.S.Reads(c, "reviewers"));
        b.Bind("reviewers", d);
        Assert.Equal((false, true), (b.S.Reads(c, "reviewers"), b.S.Reads(d, "reviewers")));
        Assert.Contains("reviewers", b.S.Readers(d));
    }

    [Fact]
    public void A_setter_replaces_its_own_set_and_a_charter_consumer_is_not_ended()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Allow, Kinds.ConsumerEnd));
        Assert.Equal(Verdict.Delivered, b.Register(a, "mine", Rule(Effect.Deny, "note@1")).Verdict);
        b.Register(a, "mine", Rule(Effect.Ask, "note@1") with { Holder = "asks" });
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
        var builders = Rule(Effect.Allow, "note@1", "*", new Test("consumer.roles", Op.Has, Value.Of("builder")));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always", builders);
        Assert.Equal((b.Tester, Effect.Allow), (b.S.Conditions.All.Single().SetBy!.Value, b.S.Conditions.All.Single().Effect));
        Assert.Equal(Verdict.Delivered, b.Send(a, Note(c, "task-2")).Verdict);   // the role's rule, not one act
        Assert.Equal(Verdict.Held, b.Send(c, Note(a)).Verdict);                 // c is no builder
    }

    [Fact]
    public void An_observer_reads_what_its_watch_matches_and_a_sink_is_recorded_only()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Bind("team", c);
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.Tester, observes = new { kind = "note@*" } }));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "provider.edit", holder = c, sink = true }));
        var note = b.Send(a, new Message("note@1", "team", "task-1"));
        var edit = b.Send(a, new Message("tool.edit@1", "provider.edit", "task-1"));
        Assert.Equal(new[] { note.Seq }, b.Owed("window"));
        Assert.Equal(Verdict.Delivered, edit.Verdict);
        Assert.Empty(b.Owed("provider.edit"));
        Assert.Contains("window", b.S.Readers(b.Tester));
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
        Assert.Equal([(Kinds.Opened, Kinds.Record, null, null), (Kinds.Interrupted, null, (long?)a, (long?)taken.Seq)],
            open.Messages.Take(2).Select(m => (m.Message.Kind, m.Message.To, m.Message.About, m.Message.Re)));   // where this run began, before what it interrupted
        Assert.Equal(["noted", "noted"], b.All.Messages.Where(m => m.Message.Kind == Kinds.Opened).Select(m => b.Outcome(m.Seq)));   // every open's, by no rule
        Assert.Equal("interrupted", b.Outcome(taken.Seq));
    }

    [Fact]
    public void An_act_caught_in_place_starts_with_its_verdict_and_finishes_with_its_senders_answer()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "tool.edit", holder = a, sink = true }));
        var edit = b.Send(a, new Message("tool.edit@1", "tool.edit", "task-1") { Request = true, Deadline = b.Now.AddMinutes(5) });
        Assert.Equal(new[] { "allowed", "started" }, b.All.Decisions.Where(d => d.Seq == edit.Seq).Select(d => d.Outcome));
        b.Ack(a, edit.Made!.Value, Done("tool.edited@1") with { Body = "ok" });   // the sink's holder sent it, so its answer carries the receipt
        Assert.Equal("finished", b.Outcome(edit.Seq));
    }

    [Fact]
    public void A_note_is_written_and_observed_and_no_rule_decides_it()
    {
        var b = new Bench();
        var a = b.Start();
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.Tester, observes = new { kind = "said@*" } }));
        var said = b.Send(a, new Message("said@1", Kinds.Record, "task-1") { Text = "我改好了登录页" });
        Assert.Equal((Verdict.Delivered, "noted"), (said.Verdict, b.Outcome(said.Seq)));   // no rule allows said@1: a note needs none
        Assert.Equal(new[] { said.Seq }, b.Owed("window"));
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("said@1", Kinds.Record, "t") { Request = true, Deadline = b.Now.AddMinutes(1) }).Verdict);
    }

    [Fact]
    public void A_helper_chain_is_bounded_so_every_ancestor_is_judged()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, Kinds.ConsumerOpen), Rule(Effect.Allow, "note@1"),
            Rule(Effect.Deny, "note@1", "*", new Test("consumer.team", Op.Eq, Value.Of("red"))));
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
        var unread = b.Send(a, About(c, "hold@1", "t")).Seq;   // judged again, it asks a holder no one reads
        b.Register(b.Tester, "closed", Rule(Effect.Deny, "note@1"), Rule(Effect.Ask, "hold@1", "*", new Test("msg.about", Op.Eq, Value.Of(c))) with { Holder = "nobody" });
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = d }));
        foreach (var ask in b.Asks.ToList()) b.Answer(b.Tester, ask.Seq, "once");
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.All(new[] { denied, lost, held, unread }, seq => Assert.Single(b.Told(a, Kinds.Refused), m => m.Message.Re == seq));
    }

    [Fact]
    public void A_taken_request_ends_only_by_its_answer_its_withdrawal_its_makers_end_or_an_interruption_and_one_ended_unanswered_is_told_to_its_taker()
    {
        var b = new Bench();
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "tool.edit", holder = c, sink = true }));
        long Ask(Message m, long? by = null)
        {
            var seq = b.Send(a, m with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            if (by is { } p) b.Take(p, seq);
            return seq;
        }
        string Told(long seq) => string.Join(", ", b.All.Messages.Where(m => m.Message.Re == seq).Select(m => $"{m.Message.About} {m.Message.Kind}"));

        var (untaken, pastDeadline, own, caught, answered) = (Ask(Note(d)), Ask(Note(c), c), Ask(Note(a), a), Ask(new Message("note@1", "tool.edit", "task-1")),
            Ask(Note(c), c));
        b.Pass(TimeSpan.FromMinutes(5));   // only the untaken one ends: the taken ones end by their answer, or with their asker below
        b.Reply(c, answered);
        var (withdrawn, ownWithdrawn) = (Ask(Note(c), c), Ask(Note(a), a));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = ownWithdrawn }));   // an asker that took its own request is its taker too
        var orphaned = Ask(Note(c), c);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        var (timedOut, ended, told) = ($"{a} {Kinds.TimedOut}", $"{c} {Kinds.Ended}", $"{a} {Kinds.Ended}");
        Assert.Equal([timedOut, ended, "", ended, $"{a} done@1", $"{ended}, {told}", $"{told}, {told}", ended],   // an ended consumer is told nothing; a sink's holder took it
            new[] { untaken, pastDeadline, own, caught, answered, withdrawn, ownWithdrawn, orphaned }.Select(Told));   // a withdrawal is told to its sender too
        Assert.Equal("finished", b.Outcome(answered));
    }
}
