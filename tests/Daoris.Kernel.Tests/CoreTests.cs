using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class CoreTests
{
    static Message Note(long to, string subject = "task-1") => new("note@1", Boxes.Of(to), subject);

    [Fact]
    public void An_allowed_message_is_recorded_decided_and_owed_to_its_reader()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var sent = b.Send(a, Note(c));
        Assert.Equal(Verdict.Delivered, sent.Verdict);
        Assert.Equal(a, b.All.Messages.Single(m => m.Seq == sent.Seq).From);   // stamped from the handle, never from the message
        Assert.Equal("allowed", b.Outcome(sent.Seq));
        Assert.Contains(sent.Seq, b.Owed(Boxes.Of(c)));
    }

    [Fact]
    public void A_message_to_no_one_and_a_misshapen_one_are_recorded_and_go_nowhere()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(Verdict.NoAddress, b.Send(a, new Message("note@1", "nobody", "s")).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("kernel.ask", b.TesterBox, "s")).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("note@1", Boxes.Of(a), "s") { Request = true }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("note@*", Boxes.Of(a), "s")).Verdict);
        Assert.Equal(4, b.All.Messages.Count(m => m.From == a));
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
        Assert.Empty(b.Owed(Boxes.Of(c)));
        var ask = b.Asks.Single();
        Assert.Contains(ask.Seq, b.Owed("asks"));
        Assert.Equal(Verdict.Delivered, b.Send(b.Tester, Answer(ask.Seq, "once")).Verdict);
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Contains(sent.Seq, b.Owed(Boxes.Of(c)));
        Assert.Single(b.To(Boxes.Of(a), Kinds.Released));
        Assert.Empty(b.S.Conditions.All);   // once grants nothing beyond this act
        Assert.Equal(Verdict.Held, b.Send(a, Note(c)).Verdict);
    }

    [Fact]
    public void Always_grants_exactly_the_act_shown()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Send(b.Tester, Answer(b.Asks.Single().Seq, "always"));
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Equal(Verdict.Delivered, b.Send(a, Note(c)).Verdict);
        Assert.Equal(Verdict.Held, b.Send(a, Note(c, "task-2")).Verdict);
    }

    [Fact]
    public void Refuse_ends_the_held_message_and_tells_its_sender()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Send(b.Tester, Answer(b.Asks.Single().Seq, "refuse"));
        Assert.Equal("refused", b.Outcome(sent.Seq));
        Assert.Empty(b.Owed(Boxes.Of(c)));
        Assert.Single(b.To(Boxes.Of(a), Kinds.Refused));
    }

    [Fact]
    public void Every_holder_is_asked_and_each_must_allow()
    {
        var b = new Bench();
        var (a, c, reviewer) = (b.Start(), b.Start(), b.Start());
        b.Bind("reviewers", reviewer);
        b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Ask, "note@1") with { Holder = "reviewers" }, Rule(Effect.Ask, "note@1") with { Holder = b.TesterBox });
        var sent = b.Send(a, Note(c));
        Assert.Equal(Verdict.Held, sent.Verdict);
        var asks = b.All.Messages.Where(m => m.Message.Kind == Kinds.Ask).ToList();
        Assert.Equal(new[] { "reviewers", b.TesterBox }, asks.Select(m => m.Message.To));
        Assert.Equal(Verdict.Denied, b.Send(c, Answer(asks[0].Seq, "once")).Verdict);   // not c's to answer
        b.Send(reviewer, Answer(asks[0].Seq, "once"));
        Assert.Equal("held", b.Outcome(sent.Seq));
        b.Send(b.Tester, Answer(asks[1].Seq, "once"));
        Assert.Equal("released", b.Outcome(sent.Seq));
        Assert.Equal("late", b.Outcome(b.Send(reviewer, Answer(asks[0].Seq, "once")).Seq));
    }

    [Fact]
    public void A_release_is_judged_again_under_the_conditions_now()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Register(b.Tester, "later", Rule(Effect.Deny, "note@1"));
        b.Send(b.Tester, Answer(b.Asks.Single().Seq, "once"));
        Assert.Equal("denied", b.Outcome(sent.Seq));
        Assert.Empty(b.Owed(Boxes.Of(c)));
    }

    [Fact]
    public void An_unanswered_ask_times_out_and_its_sender_is_told()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c));
        b.Pass(Core.AskWait);
        Assert.Equal("timed_out", b.Outcome(sent.Seq));
        Assert.Single(b.To(Boxes.Of(a), Kinds.TimedOut));
        Assert.Empty(b.S.Requests);
    }

    [Fact]
    public void A_request_ends_once_by_its_reply_or_untaken_at_its_deadline()
    {
        var b = new Bench();
        var (a, c, other) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var ask = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) });
        Assert.Equal(Verdict.Denied, b.Send(other, new Message("reply@1", Boxes.Of(a), "task-1") { ReplyTo = ask.Seq }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(c, new Message("reply@1", Boxes.Of(other), "task-1") { ReplyTo = ask.Seq }).Verdict);
        var reply = b.Send(c, new Message("reply@1", Boxes.Of(a), "task-1") { ReplyTo = ask.Seq });
        Assert.Contains(reply.Seq, b.Owed(Boxes.Of(a)));
        Assert.Equal("late", b.Outcome(b.Send(c, new Message("reply@1", Boxes.Of(a), "task-1") { ReplyTo = ask.Seq }).Seq));

        var second = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) });
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(second.Seq, b.To(Boxes.Of(a), Kinds.TimedOut).Single().Message.Cause);
    }

    [Fact]
    public void A_taken_request_outlives_its_deadline_and_ends_by_its_answer_its_withdrawal_or_its_makers_end()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        long Taken(string subject)
        {
            var seq = b.Send(a, Note(c, subject) with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            b.Step(new Command.Take(c, Boxes.Of(c), seq));
            return seq;
        }
        var (answered, withdrawn, orphaned) = (Taken("task-1"), Taken("task-2"), Taken("task-3"));
        Assert.Null(b.S.NextDue(b.Now));   // no time runs for a take
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal([answered, withdrawn, orphaned], b.S.Requests.Keys.Order());
        Assert.Equal("it is taken already", Core.Step(b.S, new Command.Take(c, Boxes.Of(c), answered), b.Now).Sent!.Reason);   // taken, not past its deadline
        b.Send(c, new Message("done@1", Boxes.Of(a), "task-1") { ReplyTo = answered });
        Assert.Equal("finished", b.Outcome(answered));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        Assert.Equal([orphaned], b.S.Requests.Keys);   // the withdrawal closed it, before its maker's end could
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        Assert.Empty(b.S.Requests);
        Assert.Equal([withdrawn, orphaned], b.To(Boxes.Of(c), Kinds.Ended).Select(m => m.Message.Cause!.Value));
        Assert.DoesNotContain(b.All.Messages, m => m.Message.Kind == Kinds.TimedOut);
    }

    [Fact]
    public void A_request_given_back_is_untaken_read_again_and_past_its_deadline_times_out()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var seq = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
        b.Step(new Command.Take(c, Boxes.Of(c), seq));
        b.Step(new Command.Nack(c, Boxes.Of(c), seq));
        Assert.Equal(b.Now.AddMinutes(5), b.S.NextDue(b.Now));   // untaken: its take-by time holds again
        b.Step(new Command.Take(c, Boxes.Of(c), seq));
        Assert.Equal(["allowed", "started", "given_back", "started"], b.All.Decisions.Where(d => d.Seq == seq).Select(d => d.Outcome));
        b.Step(new Command.Nack(c, Boxes.Of(c), seq));
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(seq, b.To(Boxes.Of(a), Kinds.TimedOut).Single().Message.Cause);
        Assert.Empty(b.S.Requests);
    }

    [Fact]
    public void A_request_taken_by_a_consumer_that_ends_is_interrupted_whether_read_at_its_box_or_at_an_address_bound_to_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        b.Bind("reviewers", c);
        long Taken(string at)
        {
            var seq = b.Send(a, new Message("note@1", at, "task-1") { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            b.Step(new Command.Take(c, at, seq));
            return seq;
        }
        var (own, bound) = (Taken(Boxes.Of(c)), Taken("reviewers"));
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }));
        Assert.Empty(b.S.Requests);
        Assert.Equal([own, bound], b.To(Boxes.Of(a), Kinds.Interrupted).Select(m => m.Message.Cause!.Value));   // its act may have started: never ended for another
        Assert.Equal(["interrupted", "interrupted"], new[] { own, bound }.Select(b.Outcome));
    }

    [Fact]
    public void A_held_request_ends_timed_out_at_its_own_deadline_and_its_asks_close_with_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var sent = b.Send(a, Note(c) with { Request = true, Deadline = b.Now.AddMinutes(5) });   // nothing allows it: held, the fallback asked
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(("timed_out", (long?)sent.Seq), (b.Outcome(sent.Seq), b.To(Boxes.Of(a), Kinds.TimedOut).Single().Message.Cause));
        Assert.Empty(b.S.Requests);   // its ask too, long before the ask's own wait
    }

    [Fact]
    public void A_late_tick_ends_a_scheduled_request_past_its_deadline_before_routing_it()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "tool.edit", holder = Boxes.Of(a), sink = true }));
        var edit = b.Send(a, new Message("tool.edit@1", "tool.edit", "task-1") { Request = true, NotBefore = b.Now.AddMinutes(1), Deadline = b.Now.AddMinutes(2) });
        b.Pass(TimeSpan.FromMinutes(3));
        Assert.Equal(["scheduled", "timed_out"], b.All.Decisions.Where(d => d.Seq == edit.Seq).Select(d => d.Outcome));   // never caught by the sink and taken
        Assert.Equal(edit.Seq, b.To(Boxes.Of(a), Kinds.TimedOut).Single().Message.Cause);
        Assert.Empty(b.S.Requests);
    }

    [Fact]
    public void A_withdrawal_after_the_deadline_and_before_the_tick_is_told_timed_out()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Allow, Kinds.Withdraw));
        Message Asked(string kind, int due = 0) => new(kind, Boxes.Of(c), "task-1")
            { Request = true, Deadline = b.Now.AddMinutes(5), NotBefore = due > 0 ? b.Now.AddMinutes(due) : null };
        long[] waiting = [b.Send(a, Asked("note@1")).Seq, b.Send(a, Asked("hold@1")).Seq, b.Send(a, Asked("note@1", due: 1)).Seq];   // open, held, a timer
        b.Now += TimeSpan.FromMinutes(5);
        foreach (var seq in waiting) b.Send(a, Verb(Kinds.Withdraw, new { seq }));
        Assert.Equal([Kinds.TimedOut, Kinds.TimedOut, Kinds.TimedOut],
            waiting.Select(seq => b.All.Messages.Single(m => m.Message.Cause == seq && m.Message.To == Boxes.Of(a)).Message.Kind));
    }

    [Fact]
    public void A_timer_waits_for_its_time_and_is_judged_again_when_it_fires()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var timer = b.Send(a, Note(c) with { NotBefore = b.Now.AddMinutes(10) });
        var stopped = b.Send(a, Note(c, "task-2") with { NotBefore = b.Now.AddMinutes(10) });
        Assert.Equal(Verdict.Scheduled, timer.Verdict);
        Assert.Equal(b.Now.AddMinutes(10), b.S.NextDue(b.Now));
        b.Register(b.Tester, "later", Rule(Effect.Deny, "note@1", "*", new Test("msg.subject", Op.Eq, Value.Of("task-2"))));
        b.Pass(TimeSpan.FromMinutes(9));
        Assert.Empty(b.Owed(Boxes.Of(c)));
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("fired", b.Outcome(timer.Seq));
        Assert.Equal("denied", b.Outcome(stopped.Seq));
        Assert.Equal(new[] { timer.Seq }, b.Owed(Boxes.Of(c)));
    }

    [Fact]
    public void A_reader_settles_what_it_is_handed_and_says_when_what_it_gives_back_comes_again()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var sent = b.Send(a, Note(c));
        b.Step(new Command.Ack(a, Boxes.Of(c), sent.Seq));   // not a's box: nothing happens
        b.Step(new Command.Nack(c, Boxes.Of(c), sent.Seq, b.Now.AddMinutes(3)));
        Assert.Equal((b.Now.AddMinutes(3), 1), (b.S.Pending[Boxes.Of(c)][sent.Seq].NextAt, b.S.Pending[Boxes.Of(c)][sent.Seq].Attempts));
        b.Step(new Command.Nack(c, Boxes.Of(c), sent.Seq));
        Assert.Equal((null, 2), (b.S.Pending[Boxes.Of(c)][sent.Seq].NextAt, b.S.Pending[Boxes.Of(c)][sent.Seq].Attempts));
        b.Step(new Command.Ack(c, Boxes.Of(c), sent.Seq));
        Assert.Empty(b.Owed(Boxes.Of(c)));
        Assert.Contains((Boxes.Of(c), sent.Seq), b.All.Done);
    }

    [Fact]
    public void A_helper_is_its_starters_child_and_ends_with_it()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConsumerOpen));
        var helper = b.Start(from: a);
        Assert.Equal(a, b.S.Consumers[helper].Parent);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a, reason = "done" }));
        Assert.NotNull(b.S.Consumers[helper].Ended);
        Assert.Equal(Boxes.Of(helper), b.To(Boxes.Of(a), Kinds.Ended).Single().Message.Subject);   // a helper's end tells its parent
        Assert.Equal(Boxes.Of(a), b.To(b.TesterBox, Kinds.Ended).Single().Message.Subject);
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
        b.Reopen(Bench.Charter with { Members = [.. Bench.Charter.Members, Attrs.None.With("role", "hal")] });
        Assert.All(new[] { last, agent, helper }, id => Assert.NotNull(b.S.Consumers[id].Ended));
        Assert.Equal(["tester", "hal"], b.S.Members.Select(id => (b.S.Consumers[id].Attrs["role"] as Value.Text)?.V));   // made in the charter's order
        Assert.All(b.S.Members, id => Assert.True(id > helper));   // each made again, its id never one used before
        Assert.Empty(b.S.Requests);   // what the last run asked ended with it
    }

    [Fact]
    public void A_stored_rule_ends_with_its_setter_so_none_of_the_last_runs_is_in_force_after_a_reopen()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Ask, "ask@1") with { Holder = b.TesterBox });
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
        b.Register(a, "mine", Rule(Effect.Ask, "note@1") with { Holder = b.TesterBox });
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
        b.Send(b.Tester, Answer(b.Asks.Single().Seq, "always", builders));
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
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.TesterBox, observes = new { kind = "note@*" } }));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "provider.edit", holder = Boxes.Of(c), sink = true }));
        var note = b.Send(a, Note(c));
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
        b.Step(new Command.Take(c, Boxes.Of(c), taken.Seq));
        Assert.Equal("started", b.Outcome(taken.Seq));
        var open = b.Reopen();   // the kernel stopped and opened again
        Assert.Equal([(Kinds.Opened, Kinds.Record, (long?)null), (Kinds.Interrupted, Boxes.Of(a), taken.Seq)],
            open.Messages.Take(2).Select(m => (m.Message.Kind, m.Message.To, m.Message.Cause)));   // where this run began, before what it interrupted
        Assert.Equal(["noted", "noted"], b.All.Messages.Where(m => m.Message.Kind == Kinds.Opened).Select(m => b.Outcome(m.Seq)));   // every open's, by no rule
        Assert.Equal("interrupted", b.Outcome(taken.Seq));
        Assert.DoesNotContain(taken.Seq, b.Owed(Boxes.Of(c)));
    }

    [Fact]
    public void An_act_caught_in_place_starts_with_its_verdict_and_finishes_with_the_callers_reply()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "tool.edit", holder = Boxes.Of(a), sink = true }));
        var edit = b.Send(a, new Message("tool.edit@1", "tool.edit", "task-1") { Request = true, Deadline = b.Now.AddMinutes(5) });
        Assert.Equal(new[] { "allowed", "started" }, b.All.Decisions.Where(d => d.Seq == edit.Seq).Select(d => d.Outcome));
        b.Send(a, new Message("tool.edited@1", Boxes.Of(a), "task-1") { ReplyTo = edit.Seq, Body = "ok" });
        Assert.Equal("finished", b.Outcome(edit.Seq));
    }

    [Fact]
    public void A_note_is_written_and_observed_and_no_rule_decides_it()
    {
        var b = new Bench();
        var a = b.Start();
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.TesterBox, observes = new { kind = "said@*" } }));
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
        var timer = b.Send(a, Note(c) with { NotBefore = b.Now.AddMinutes(10) });
        Assert.Equal(Verdict.Held, timer.Verdict);
        b.Send(b.Tester, Answer(b.Asks.Single().Seq, "once"));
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
        Assert.Equal(held.Seq, b.To(Boxes.Of(a), Kinds.Ended).Single().Message.Cause);   // its sender told, as a call learns its end
        Assert.Empty(b.S.Requests);
        Assert.Equal(Verdict.Denied, b.Send(c, Verb(Kinds.Withdraw, new { seq = held.Seq })).Verdict);
        var later = b.S.LastSeq + 2;   // a timer due with the one withdrawing it, and stepped after it
        b.Send(a, Verb(Kinds.Withdraw, new { seq = later }) with { NotBefore = b.Now.AddMinutes(1) });
        Assert.Equal(later, b.Send(a, Verb(Kinds.Withdraw, new { seq = held.Seq }) with { NotBefore = b.Now.AddMinutes(1) }).Seq);
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("cancelled", b.Outcome(later));
        Assert.Single(b.To(Boxes.Of(a), Kinds.Ended), m => m.Message.Cause == later);
    }

    [Fact]
    public void A_timer_or_a_held_message_that_cannot_go_when_its_time_comes_is_told_to_its_sender()
    {
        var b = new Bench();
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Register(b.Tester, "open", Rule(Effect.Allow, "note@1"), Rule(Effect.Allow, "ping@1"));
        var denied = b.Send(a, Note(c) with { NotBefore = b.Now.AddMinutes(1) }).Seq;
        var lost = b.Send(a, new Message("ping@1", Boxes.Of(d), "t") { NotBefore = b.Now.AddMinutes(1) }).Seq;
        var held = b.Send(a, new Message("hold@1", Boxes.Of(d), "t")).Seq;
        var unread = b.Send(a, new Message("hold@1", Boxes.Of(c), "t")).Seq;   // judged again, it asks a holder no one reads
        b.Register(b.Tester, "closed", Rule(Effect.Deny, "note@1"), Rule(Effect.Ask, "hold@1", Boxes.Of(c)) with { Holder = "nobody" });
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = d }));
        foreach (var ask in b.Asks.ToList()) b.Send(b.Tester, Answer(ask.Seq, "once"));
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.All(new[] { denied, lost, held, unread }, seq => Assert.Single(b.To(Boxes.Of(a), Kinds.Refused), m => m.Message.Cause == seq));
    }

    [Fact]
    public void A_taken_request_ended_without_its_answer_is_told_to_its_taker()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var (asker, taker) = (Boxes.Of(a), Boxes.Of(c));
        b.Policy(Rule(Effect.Allow, "*"));
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "tool.edit", holder = taker, sink = true }));
        long Ask(string to, long? by = null)
        {
            var seq = b.Send(a, new Message("note@1", to, "task-1") { Request = true, Deadline = b.Now.AddMinutes(5) }).Seq;
            if (by is { } p) b.Step(new Command.Take(p, to, seq));
            return seq;
        }
        string Told(long seq) => string.Join(", ", b.All.Messages.Where(m => m.Message.Cause == seq).Select(m => $"{m.Message.To} {m.Message.Kind}"));

        var (untaken, pastDeadline, own, caught) = (Ask(taker), Ask(taker, c), Ask(asker, a), Ask("tool.edit"));
        b.Pass(TimeSpan.FromMinutes(5));   // only the untaken one ends: the taken ones end with their asker below
        var (withdrawn, ownWithdrawn) = (Ask(taker, c), Ask(asker, a));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = withdrawn }));
        b.Send(a, Verb(Kinds.Withdraw, new { seq = ownWithdrawn }));   // an asker that took its own request is its taker too
        var orphaned = Ask(taker, c);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        var (timedOut, ended, told) = ($"{asker} {Kinds.TimedOut}", $"{taker} {Kinds.Ended}", $"{asker} {Kinds.Ended}");
        Assert.Equal([timedOut, ended, "", "", $"{ended}, {told}", $"{told}, {told}", ended],   // an ended box or a sink is told nothing
            new[] { untaken, pastDeadline, own, caught, withdrawn, ownWithdrawn, orphaned }.Select(Told));   // a withdrawal is told to its sender too
    }
}
