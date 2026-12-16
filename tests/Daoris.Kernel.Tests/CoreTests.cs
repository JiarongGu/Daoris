using System.Text.Json.Nodes;
using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class CoreTests
{
    static Message Note(long about, string subject = "task-1") => About(about, "note@1", subject);

    [Fact]
    public void The_gate_can_allow_a_child_to_withdraw_for_a_maker()
    {
        var b = new Bench();
        var owner = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        var seq = b.Send(b.Tester, Note(owner) with { Key = "q", Request = true, Deadline = b.Now.AddHours(1) }).Seq;
        Assert.Equal(Verdict.Admitted, b.Step(new Command.Withdraw(owner, "q", owner, "s")).Sent!.Verdict);
        Assert.Equal(Kinds.Ended, b.All.Closed[seq].Word);
    }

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
    public void Misshapen_input_is_refused_the_record_takes_its_batch_and_no_reading_has_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Group("all", ["*"], limit: 100);
        b.Join("all", c);
        var request = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddHours(1) }).Seq;
        var taken = b.Take(c, request);
        Message[] sent =
        [
            About(b.Tester, Kinds.Ask), Broadcast(Kinds.Opened), Note(a) with { Kind = "note@*" },   // the kernel's kinds are the kernel's; a kind is no glob
            Note(a) with { Request = true }, Note(a) with { Request = true, Deadline = b.Now.AddMinutes(1), Due = b.Now.AddMinutes(5) },
            Verb(Kinds.Withdraw, new { seq = 1 }) with { About = a }, Note(a) with { Attrs = Attrs.None.With("size", double.NaN) }, Note(a) with { Body = null! },
            Verb(Kinds.ConsumerOpen, new { attrs = new { flag = true } }), Verb(Kinds.ConsumerAttrs, new { consumer = a, attrs = new { size = new { nested = 1 } } }),
            Verb(Kinds.ConsumerAttrs, new { consumer = a, attrs = new { tags = new[] { "x", null } } }),
            new Message(Kinds.ConditionRegister, "kernel") { Body = """{"origin":"x","conditions":[42]}""" },
        ];
        Message?[] answers = [null, Done() with { About = a }, Done("other@1") with { Request = true, Deadline = b.Now.AddHours(1) }, Done() with { Key = "k" }];
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        foreach (var command in sent.Select(m => (Command)new Command.Send(a, m)).Concat(answers.Select(m => new Command.Ack(c, taken, m))))
        {
            var rows = b.S.Readings.Values.Sum(l => l.Count);
            var o = b.Step(command);
            Assert.Equal(Verdict.Denied, o.Sent!.Verdict);
            if (command is Command.Send) Assert.Contains(o.Changes.Messages, m => m.Seq == o.Sent.Seq);   // every send is in the record, refused or not
            store.Commit(o.Changes);   // what it wrote, nothing malformed
            Assert.Equal(rows, b.S.Readings.Values.Sum(l => l.Count));
        }
        Assert.Contains(request, b.S.Requests.Keys);   // no misshapen answer ended its request
    }

    [Theory]
    [InlineData(true, Kinds.Ended)]
    [InlineData(true, Kinds.TimedOut)]
    [InlineData(true, Kinds.Interrupted)]
    [InlineData(true, Kinds.Refused)]
    [InlineData(false, Kinds.Refused)]
    [InlineData(false, Kinds.TimedOut)]
    [InlineData(false, Kinds.Released)]
    public void A_resend_recovers_the_recorded_word_without_an_original_caller(bool request, string word)
    {
        var b = new Bench();
        var (maker, reader) = (b.Start(), b.Start());
        var message = (request ? Note(reader) with { Request = true, Deadline = b.Now + FakeClock.Retry }
            : Verb(Kinds.ConsumerOpen, new { })) with { Key = "k" };
        if (request && word != Kinds.Refused) b.Policy(Rule(Effect.Allow, message.Kind));
        var seq = b.Send(maker, message).Seq;
        switch (word)
        {
            case Kinds.Interrupted: b.Take(reader, seq); b.Pass(FakeClock.Lease); break;
            case Kinds.TimedOut: b.Pass(request ? FakeClock.Retry : Core.AskWait); break;
            case Kinds.Refused: b.Reply(b.Tester, b.Asks.Single().Seq, Said("refuse") with { Text = "no" }); break;
            case Kinds.Released: b.Answer(b.Tester, b.Asks.Single().Seq, "once"); break;
        }
        var made = word == Kinds.Released ? b.S.LastConsumer : (long?)null;
        b.Reopen();
        var resend = b.Step(new Command.Send(b.Tester, message, Call: true));
        Assert.Equal(new Answer(seq, null, word, word == Kinds.Refused ? "no" : null, null, made), resend.Answered);
        b.WithRecord(store => Assert.Equal(resend.Answered, store.Ending(seq)));
        Assert.True(resend.Changes.Empty);
    }

    [Fact]
    public void A_keyed_message_released_to_a_timer_keeps_its_ending_when_held_again_and_withdrawn()
    {
        var b = new Bench();
        var sender = b.Start();
        var note = Broadcast("note@1") with { Key = "timer", Due = b.Now.AddHours(1) };
        var timer = b.Send(sender, note);
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        b.Policy(Rule(Effect.Allow, Kinds.Withdraw), Rule(Effect.Ask, note.Kind));
        b.Pass(TimeSpan.FromHours(1));
        Assert.Contains(timer.Seq, b.S.Held.Keys);
        Assert.Equal(timer.Seq, b.Step(new Command.Send(b.Tester, note, Call: true)).Answered?.Seq);
        Assert.Equal(Verdict.Admitted, b.Send(sender, Verb(Kinds.Withdraw, new { seq = timer.Seq })).Verdict);
        b.WithRecord(store => Assert.Equal(Kinds.Released, store.Ending(timer.Seq)?.Word));
    }

    [Fact]
    public void A_message_nothing_allows_is_held_and_asked_through_gate_ask_and_its_answer_refuses_it_releases_it_once_or_grants_it_always()
    {
        foreach (var answer in new[] { "refuse", "once", "always" })
        {
            var b = new Bench();
            var (a, c) = (b.Start(), b.Start());
            var sent = b.Step(new Command.Send(a, Note(c), Call: true)).Sent!;
            var ask = b.Asks.Single();
            var shown = JsonNode.Parse(ask.Message.Body)!;
            Assert.Equal((Verdict.Held, (long?)null, (long?)sent.Seq, "note@1", a),
                (sent.Verdict, ask.Message.About, ask.Message.Re, (string?)shown["kind"], (long)shown["from"]!));
            Assert.Equal([$"@{a}"], Asked(ask));   // a broadcast, re the held message, showing the act and the level nothing allowed
            Assert.Empty(b.Unread(c));
            const string reason = "finish the checks first";
            b.Reply(b.Tester, ask.Seq, Said(answer) with { Text = reason });
            var refused = answer == "refuse";
            var notice = Assert.Single(b.Told(a, refused ? Kinds.Refused : Kinds.Released));
            Assert.Equal((refused ? "refused" : "released", refused ? 0 : 1), (b.Outcome(sent.Seq), b.Unread(c).Count()));
            Assert.Equal((refused ? reason : null, refused ? reason : null), (notice.Message.Text, Assert.Single(b.All.Answers).Answer.Reason));
            Assert.Equal([answer == "always" ? Verdict.Admitted : Verdict.Held, Verdict.Held, Verdict.Held],
                new[] { Note(c), Note(c, "task-2"), Note(a) }.Select(m => b.Send(a, m).Verdict));   // always grants exactly the act shown, once and refuse nothing
        }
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
        Assert.Equal(Verdict.Admitted, b.Send(a, Note(c)).Verdict);   // each rule and the lacking level granted, for exactly this act
    }

    [Fact]
    public void An_always_answers_only_at_the_level_it_was_given_for_and_adds_no_deny()
    {
        var b = new Bench();
        var parent = b.Start();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1"));
        var ask = b.S.Conditions.All.Single(c => c.Effect == Effect.Ask);
        Assert.Equal(Verdict.Denied, b.Register(parent, "mine", Rule(Effect.Allow, "note@1") with { Answers = ask.Id }).Verdict);
        var helper = b.Start(from: parent);
        b.Send(parent, Note(parent));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always");
        Assert.Equal(Verdict.Admitted, b.Send(parent, Note(parent)).Verdict);
        Assert.Equal(Verdict.Held, b.Send(helper, Note(parent)).Verdict);   // the parent's answer is not the helper's
        var deny = Rule(Effect.Deny, "*");
        Assert.Equal(Verdict.Denied, b.Answer(b.Tester, b.Asks.Last().Seq, "always", deny).Verdict);
    }

    [Fact]
    public void An_ask_is_taken_and_answered_by_acknowledging_it_and_a_held_request_keeps_its_own_deadline()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Ask, "other@1") with { AskFor = TimeSpan.FromMinutes(5) });
        var held = b.Send(a, Note(c, "t2") with { Kind = "other@1", Deadline = b.Now.AddMinutes(3) }).Seq;   // no request: no take-by time
        var request = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(3), Kind = "other@1" }).Seq;
        var (ask, its) = (b.Take(b.Tester, b.Asks.First().Seq), b.Asks.Last().Seq);
        b.Take(b.Tester, its);
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(("held", "timed_out"), (b.Outcome(held), b.Outcome(request)));   // taken: the ask's take-by time no longer runs, the request's own still does
        Assert.Equal((long?)its, b.Told(b.Tester, Kinds.Ended).Single().Message.Re);   // its ask ended with it, its taker told
        Assert.Equal(Verdict.Admitted, b.Ack(b.Tester, ask, Said("once")).Verdict);
        Assert.Equal("released", b.Outcome(held));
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
        Assert.Equal(a, b.S.Consumers[b.All.Answers.Single(x => x.Answer.Seq == held).Answer.Made!.Value].Parent);   // the one its release made, for its caller to attach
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
        Assert.Equal(Value.Of("Denied"), b.All.Messages.Single(m => m.Message.Kind == Kinds.RequestClosed).Message.Attrs["verdict"]);
        Assert.Empty(b.Unread(c));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_answer_is_the_takers_acknowledgement_and_ends_its_request_once(bool watched)
    {
        var b = new Bench();
        var (a, c, other) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        Message Act(string subject) => Note(c, subject) with { Request = true, Deadline = b.Now.AddMinutes(5) };
        var attrs = watched ? Attrs.None.With("watchEnd", "true") : Attrs.None;
        var (ask, withdrawn) = (b.Send(a, Act("task-1")).Seq, b.Send(a, Act("task-2") with { Attrs = attrs }).Seq);
        var (taken, cut) = (b.Take(c, ask), b.Take(c, withdrawn));
        Assert.Equal(Verdict.Denied, b.Ack(other, taken, Done()).Verdict);   // not its take
        var answer = b.Ack(c, taken, Done());
        Assert.Equal(("finished", (long?)a, (long?)ask), (b.Outcome(ask), b.All.Messages.Single(m => m.Seq == answer.Seq).Message.About,
            b.All.Messages.Single(m => m.Seq == answer.Seq).Message.Re));   // the kernel made it about the request's maker, re the request
        Assert.Contains(answer.Seq, b.Unread(a));
        Assert.Equal(Verdict.Denied, b.Ack(c, taken, Done()).Verdict);   // once: the take ended with it
        Assert.Single(b.All.Decisions, d => d.Seq == ask && d.Outcome == "finished");

        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        var late = b.Ack(c, cut, Done()).Seq;
        Assert.Equal("late", b.Outcome(late));
        var notice = b.All.Messages.SingleOrDefault(m => m.Message.Kind == Kinds.RequestLate);
        if (watched) Assert.True(b.All.Decisions.FindIndex(d => d.Seq == late) < b.All.Decisions.FindIndex(d => d.Seq == notice!.Seq));
        else Assert.Null(notice);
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
        Assert.Equal((true, Verdict.Admitted), (b.S.Requests[act].Taken, b.Ack(c, later[1], Done()).Verdict));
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
        var (lapsed, renewed) = (Act("task-1"), Act("task-2"));
        var kept = new[] { lapsed, renewed }.Select(seq => b.Take(c, seq)).ToList()[1];
        var work = b.Send(a, Broadcast("work.run@1") with { Request = true, Deadline = b.Now.AddHours(2) }).Seq;
        b.Take(c, work);
        b.Pass(FakeClock.Lease / 4);
        Assert.Equal(("interrupted", "started"), (b.Outcome(work), b.Outcome(lapsed)));   // the group's lease, not the open's
        b.Pass(FakeClock.Lease / 4);
        b.Step(new Command.Renew(c, kept));
        b.Pass(FakeClock.Lease / 2);
        Assert.Equal(("interrupted", "started"), (b.Outcome(lapsed), b.Outcome(renewed)));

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
        var again = b.Take(c, seq);
        Assert.Equal(["allowed", "started", "given_back", "started"], b.All.Decisions.Where(d => d.Seq == seq).Select(d => d.Outcome));
        b.Step(new Command.GiveBack(c, again, b.Now));
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(seq, b.Told(a, Kinds.TimedOut).Single().Message.Re);
        Assert.Empty(b.S.Requests);
    }

    [Theory]
    [InlineData(-1, Kinds.TimedOut)]
    [InlineData(0, Kinds.TimedOut)]
    [InlineData(1, Kinds.Ended)]
    public void A_lapse_restores_the_deadline_before_a_withdrawal_due_at_that_instant(int offset, string ending)
    {
        var b = new Bench();
        var reader = b.Start();
        b.Group("team", ["work.*"], startAtCommit: true);
        b.Join("team", reader);
        var lapse = b.Now + FakeClock.Lease;
        var seq = b.Send(b.Tester, Broadcast("work.run@1") with { Request = true, Deadline = lapse.AddSeconds(offset) }).Seq;
        b.Take(reader, seq);
        Assert.Equal(Verdict.Scheduled, b.Send(b.Tester, Verb(Kinds.Withdraw, new { seq }) with { Due = lapse }).Verdict);
        b.Pass(FakeClock.Lease + TimeSpan.FromMinutes(1));
        var notice = b.All.Messages.Single(m => m.Message.Re == seq && m.Message.About == b.Tester);
        Assert.Equal((ending, ending), (notice.Message.Kind, b.All.Closed[seq].Word));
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
        (Func<Bench, long, Message> Sent, TimeSpan Wait, Action<Bench, long, long, long> Door)[] doors =   // a door is handed the bench, the maker, the reader, the seq
        [
            (Asked("note@1"), five, withdraw), (Asked("hold@1"), five, withdraw), (Asked("note@1", due: 1), five, withdraw),   // open, held, a timer
            (Asked("note@1"), five, (b, _, c, _) => Assert.Null(b.Read(c))),   // its read: never taken
            (Asked("hold@1"), five, tick),   // its ask closes with it, long before its own wait
            (held, five, tick),   // a held message's ask nobody takes
            (held, five, (b, _, _, _) => Assert.Null(b.Read(b.Tester))),   // its ask, the tester's to read, ends at the read, and nothing is taken
            (unallowed, Core.AskWait, tick),   // the ask for want of an allow, at the wait an ask has where its rules give none
            (public_, five, (b, _, _, seq) => Assert.Contains(b.Step(new Command.Tick()).Changes.Messages,
                m => m.Message.Re == seq && m.Message.Kind == Kinds.TimedOut)),   // one late step: due, then past its deadline, both settled before any read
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
            Assert.All(b.Asks, ask => Assert.Equal(Kinds.TimedOut, b.All.Closed[ask.Seq].Word));
            Assert.Empty(b.S.Requests);
        }
    }

    [Fact]
    public void A_timer_waits_for_its_time_and_is_judged_again_when_it_fires()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var timer = b.Send(a, Note(c) with { Due = b.Now.AddMinutes(10), Deadline = b.Now.AddMinutes(5) });   // no request: no take-by time
        var stopped = b.Send(a, Note(c, "task-2") with { Due = b.Now.AddMinutes(10) });
        Assert.Equal(Verdict.Scheduled, timer.Verdict);
        b.Register(b.Tester, "later", Rule(Effect.Deny, "note@1", new Test("msg.subject", Op.Eq, Value.Of("task-2"))));
        b.Pass(TimeSpan.FromMinutes(9));
        Assert.Empty(b.Unread(c));
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("fired", b.Outcome(timer.Seq));
        Assert.Equal("denied", b.Outcome(stopped.Seq));
        Assert.Equal(new[] { timer.Seq }, b.Unread(c));
    }

    [Fact]
    public void What_fell_due_is_settled_in_the_order_it_fell_due()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var request = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }) with { Due = b.Now.AddMinutes(3) });
        b.Pass(TimeSpan.FromMinutes(10));   // one late step: c ended before the request's deadline came
        Assert.Equal([Kinds.Ended], b.All.Messages.Where(m => m.Message.About == a && m.Message.Re == request).Select(m => m.Message.Kind));
    }

    [Fact]
    public void Ending_a_consumer_cancels_timers_and_held_messages_and_notifies_ask_takers_in_sequence_order()
    {
        var b = new Bench();
        var consumer = b.Start();
        b.Policy(Rule(Effect.Allow, "timer@1"));
        var timer = b.Send(consumer, Broadcast("timer@1") with { Due = b.Now.AddHours(1) });
        var first = b.Send(consumer, Broadcast("held@1"));
        b.S.LastSeq = int.MaxValue;
        var last = b.Send(consumer, Broadcast("held@1"));
        var asks = b.Asks.Select(a => a.Seq).ToArray();
        foreach (var ask in asks) b.Take(b.Tester, ask);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer }));
        Assert.Equal([timer.Seq, first.Seq, last.Seq], b.All.Decisions.Where(d => d.Outcome == "cancelled").Select(d => d.Seq));
        Assert.Equal(asks, b.Told(b.Tester, Kinds.Ended).Select(m => m.Message.Re!.Value));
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
        Assert.Equal(Kinds.Opened, open.Messages[0].Message.Kind);   // where this run began, first
        Assert.Equal([("allowed", 0), ("allowed", 0)], b.All.Messages.Where(m => m.Message.Kind == Kinds.Opened)
            .Select(m => (b.Outcome(m.Seq), b.All.Decisions.Last(d => d.Seq == m.Seq).By.Length)));   // every open's, judged by no rule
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
    public void A_setter_replaces_its_own_set_and_no_one_elses_and_a_charter_consumer_is_not_ended()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Allow, Kinds.ConsumerEnd));
        b.Register(a, "policy", Rule(Effect.Deny, "note@1"));   // under the tester's origin: a set of its own
        b.Register(a, "policy", Rule(Effect.Ask, "note@1"));
        Assert.Equal([(Effect.Allow, b.Tester), (Effect.Allow, b.Tester), (Effect.Ask, a)], b.S.Conditions.All.Select(c => (c.Effect, c.SetBy!.Value)));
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
        Assert.Equal(Verdict.Admitted, b.Send(a, Note(c, "task-2")).Verdict);   // the role's rule, not one act
        Assert.Equal(Verdict.Held, b.Send(c, Note(a)).Verdict);                 // c is no builder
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
            if (made.Verdict != Verdict.Admitted) break;
            deepest = made.Made!.Value;
        }
        Assert.Equal(Verdict.Denied, b.Send(deepest, Note(top)).Verdict);   // the red ancestor's deny reaches the deepest helper
    }

    [Fact]
    public void An_approval_covers_what_it_asked_so_a_release_or_a_timer_firing_asks_only_what_is_new()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var (fires, held, asked) = (b.Send(a, Note(c) with { Due = b.Now.AddMinutes(10) }).Seq, b.Send(a, Note(c, "task-2")).Seq,
            b.Send(a, Note(c, "task-3") with { Due = b.Now.AddMinutes(10) }).Seq);
        void Once(long seq) => b.Answer(b.Tester, b.Asks.First(m => m.Message.Re == seq).Seq, "once");
        Once(fires);
        Once(asked);
        b.Policy(Rule(Effect.Ask, "note@1", new Test("msg.subject", Op.Ne, Value.Of("task-1"))));
        Once(held);   // released, and held again for the rule new since its ask
        b.Pass(TimeSpan.FromMinutes(10));
        Assert.Equal(["fired", "held", "held"], new[] { fires, held, asked }.Select(b.Outcome));   // a timer nothing new asks fires
        var rule = b.S.Conditions.All.Single().Id;
        Assert.Equal([$"{rule}@{a}", $"{rule}@{a}"], b.Asks.Skip(3).SelectMany(m => Asked(m)));   // the level approved before is not asked again
        b.WithRecord(store =>
        {
            var restored = State.From(store.Load());
            foreach (var seq in new[] { held, asked }) Assert.Equal(Asked(b.Asks.First(m => m.Message.Re == seq)), restored.Approved[seq]);
        });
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
        b.Pass(TimeSpan.FromMinutes(5));   // only the untaken one ends: the taken ones end by their answer, or with their maker below
        b.Reply(c, answered);
        var (withdrawn, ownWithdrawn) = (Ask(Note(c), c), Ask(Note(a), a));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = ownWithdrawn }));   // an maker that took its own request is its taker too
        var orphaned = Ask(Note(c), c);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        var (timedOut, ended, told) = ($"{a} {Kinds.TimedOut}", $"{c} {Kinds.Ended}", $"{a} {Kinds.Ended}");
        Assert.Equal([timedOut, ended, "", ended, $"{a} done@1", $"{ended}, {told}", $"{told}, {told}", ended],   // an ended consumer is told nothing
            new[] { untaken, pastDeadline, own, grouped, answered, withdrawn, ownWithdrawn, orphaned }.Select(Told));   // a withdrawal is told to its sender too
        Assert.Equal("finished", b.Outcome(answered));
    }
}
