using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The end-of-phase review's findings (design 53, review 2, with Codex's wide review), each written to fail before its fix.</summary>
public sealed class ReviewTwoTests
{
    static Message Note(long to, string subject = "task-1") => About(to, "note@1", subject);

    static Message Request(long to, DateTimeOffset deadline, string subject = "task-1") => Note(to, subject) with { Request = true, Deadline = deadline };

    [Fact]
    public void A_registered_rule_cannot_answer_anyones_ask()
    {
        var b = new Bench();
        var (a, reviewer) = (b.Start(), b.Start());
        b.Bind("reviewers", reviewer);
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1") with { Holder = "reviewers" });
        var ask = b.S.Conditions.All.Single(c => c.Effect == Effect.Ask);
        Assert.Equal(Verdict.Denied, b.Register(a, "mine", Rule(Effect.Allow, "note@1") with { Answers = ask.Id }).Verdict);
    }

    [Fact]
    public void An_always_answers_only_at_the_level_it_was_given_for_and_adds_no_deny()
    {
        var b = new Bench();
        var parent = b.Start();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1") with { Holder = "asks" });
        var helper = b.Start(from: parent);
        b.Send(parent, Note(parent));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always");
        Assert.Equal(Verdict.Delivered, b.Send(parent, Note(parent)).Verdict);
        Assert.Equal(Verdict.Held, b.Send(helper, Note(parent)).Verdict);   // the parent's answer is not the helper's
        var deny = Rule(Effect.Deny, "*");
        Assert.Equal(Verdict.Denied, b.Answer(b.Tester, b.Asks.Last().Seq, "always", deny).Verdict);
    }

    [Fact]
    public void An_allow_counts_no_longer_once_its_setter_ends()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Allow, "note@1", "*", new Test("consumer.id", Op.Eq, Value.Of(a))));
        b.Register(a, "mine", Rule(Effect.Allow, "note@1", "*", new Test("consumer.id", Op.Eq, Value.Of(c))));
        Assert.Equal(Verdict.Delivered, b.Send(c, Note(c)).Verdict);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = a }));
        Assert.Equal(Verdict.Held, b.Send(c, Note(c)).Verdict);
    }

    [Fact]
    public void Overlapping_setters_are_each_walked_once()
    {
        var setters = Enumerable.Range(20, 4).Select(id => (long)id).ToArray();
        var rules = setters.SelectMany(by => setters.Select(of =>
            new Condition(by * 100 + of, Effect.Allow, new Match("tool.shell@1", "*", [new Test("consumer.id", Op.Eq, Value.Of(of))])) { SetBy = by })).ToList();
        var calls = 0;
        var chains = setters.ToDictionary(id => id, id => new Consumer(id, null, Attrs.None, DateTimeOffset.UnixEpoch));
        var request = new Request([chains[20]], "tool.shell@1", "shell", "t", Attrs.None, DateTimeOffset.UnixEpoch);
        var d = Gate.Decide(request, new Authority(Conditions.None, new(rules), "asks", id => { calls++; return [chains[id]]; }));
        Assert.Equal(Judged.Asked, d.Judged);   // none of them holds it to begin with
        Assert.True(calls <= setters.Length * 2, $"{calls} walks");
    }

    [Fact]
    public void An_approval_covers_what_was_asked_and_a_new_ask_is_put_at_release_and_at_firing()
    {
        var b = new Bench();
        var (a, c, reviewer) = (b.Start(), b.Start(), b.Start());
        b.Bind("reviewers", reviewer);
        var timer = b.Send(a, Note(c) with { Due = b.Now.AddMinutes(10) });
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        b.Policy(Rule(Effect.Allow, Kinds.AddressBind), Rule(Effect.Ask, "note@1") with { Holder = "reviewers" });
        b.Pass(TimeSpan.FromMinutes(10));
        Assert.Equal("held", b.Outcome(timer.Seq));
        Assert.Single(b.At("reviewers", Kinds.Ask));
        Assert.Single(b.Asks);   // what the tester approved is not asked again
    }

    [Fact]
    public void An_ask_is_taken_and_answered_by_acknowledging_it_and_an_observers_copy_is_not_the_act()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Ask, "other@1") with { Holder = "asks", AskFor = TimeSpan.FromMinutes(5) });
        b.Bind("team", c);
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.Tester, observes = new { kind = "*" } }));
        var act = b.Send(a, new Message("note@1", "team", "task-1") { Request = true, Deadline = b.Now.AddHours(1) }).Seq;
        Assert.Equal(Verdict.Denied, b.Ack(b.Tester, b.Take(b.Tester, act), Done()).Verdict);   // the observer's copy is not the act
        var held = b.Send(a, Note(c, "t2") with { Kind = "other@1" }).Seq;
        var ask = b.Take(b.Tester, b.Asks.Single().Seq);
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal("held", b.Outcome(held));   // taken: the ask's take-by time no longer runs
        Assert.Equal(Verdict.Delivered, b.Ack(b.Tester, ask, Said("once")).Verdict);
        Assert.Equal("released", b.Outcome(held));
        b.Take(c, act);
        Assert.Equal(c, b.S.Requests[act].TakenBy);
    }

    [Fact]
    public void A_reply_ends_its_request_and_opens_none()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var ask = b.Send(a, Request(c, b.Now.AddHours(1)));
        var taken = b.Take(c, ask.Seq);
        foreach (var sneaky in new[] { Done("other@1") with { Request = true, Deadline = b.Now.AddHours(1) }, Done() with { Key = "k" } })
            Assert.Equal(Verdict.Denied, b.Ack(c, taken, sneaky).Verdict);
        Assert.Contains(ask.Seq, b.S.Requests.Keys);
    }

    [Fact]
    public void A_request_to_an_address_is_answered_by_whoever_holds_it_now()
    {
        var b = new Bench();
        var (a, r1, r2) = (b.Start(), b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        b.Bind("reviewers", r1);
        var ask = b.Send(a, new Message("note@1", "reviewers", "task-1") { Request = true, Deadline = b.Now.AddHours(1) });
        b.Bind("reviewers", r2);
        Assert.Equal(Verdict.Delivered, b.Reply(r2, ask.Seq).Verdict);
    }

    [Fact]
    public void An_ask_goes_only_to_a_reader()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "other@1") with { Holder = "edits" });
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "edits", holder = a, sink = true }));
        Assert.Equal(Verdict.Denied, b.Send(a, About(c, "other@1", "t")).Verdict);   // a sink reads nothing, so it answers nothing
    }

    [Fact]
    public void Malformed_input_is_refused_and_written_safely()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Attrs = Attrs.None.With("size", double.NaN) }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel") { Body = """{"origin":"x","conditions":[42]}""" }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.ConsumerAttrs, new { consumer = a, attrs = new { tags = new[] { "x", null } } })).Verdict);
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);   // nothing malformed reaches the record
    }
}
