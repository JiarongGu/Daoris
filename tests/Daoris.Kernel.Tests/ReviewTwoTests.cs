using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The end-of-phase review's findings (design 53, review 2, with Codex's wide review), each written to fail before its fix.</summary>
public sealed class ReviewTwoTests
{
    static Message Note(long about, string subject = "task-1") => About(about, "note@1", subject);

    static Message Request(long about, DateTimeOffset deadline, string subject = "task-1") => Note(about, subject) with { Request = true, Deadline = deadline };

    [Fact]
    public void A_registered_rule_cannot_answer_anyones_ask()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1"));
        var ask = b.S.Conditions.All.Single(c => c.Effect == Effect.Ask);
        Assert.Equal(Verdict.Denied, b.Register(a, "mine", Rule(Effect.Allow, "note@1") with { Answers = ask.Id }).Verdict);
    }

    [Fact]
    public void An_always_answers_only_at_the_level_it_was_given_for_and_adds_no_deny()
    {
        var b = new Bench();
        var parent = b.Start();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1"));
        var helper = b.Start(from: parent);
        b.Send(parent, Note(parent));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always");
        Assert.Equal(Verdict.Admitted, b.Send(parent, Note(parent)).Verdict);
        Assert.Equal(Verdict.Held, b.Send(helper, Note(parent)).Verdict);   // the parent's answer is not the helper's
        var deny = Rule(Effect.Deny, "*");
        Assert.Equal(Verdict.Denied, b.Answer(b.Tester, b.Asks.Last().Seq, "always", deny).Verdict);
    }

    [Fact]
    public void Overlapping_setters_none_of_whom_holds_the_act_allow_nothing()
    {
        var setters = Enumerable.Range(20, 4).Select(id => (long)id).ToArray();
        var rules = setters.SelectMany(by => setters.Select(of =>
            new Condition(by * 100 + of, Effect.Allow, new Match("tool.shell@1", [new Test("consumer.id", Op.Eq, Value.Of(of))])) { SetBy = by })).ToList();
        var chains = setters.ToDictionary(id => id, id => new Consumer(id, null, Attrs.None, DateTimeOffset.UnixEpoch));
        var request = new Request([chains[20]], "tool.shell@1", "t", Attrs.None, DateTimeOffset.UnixEpoch);
        Assert.Equal(Judged.Asked, Gate.Decide(request, new Authority(Conditions.None, new(rules), id => [chains[id]])).Judged);   // none of them holds it to begin with
    }

    [Fact]
    public void An_ask_is_taken_and_answered_by_acknowledging_it_and_a_held_request_keeps_its_own_deadline()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"), Rule(Effect.Ask, "other@1") with { AskFor = TimeSpan.FromMinutes(5) });
        var held = b.Send(a, Note(c, "t2") with { Kind = "other@1", Deadline = b.Now.AddMinutes(3) }).Seq;   // no request: no take-by time
        var request = b.Send(a, Request(c, b.Now.AddMinutes(3)) with { Kind = "other@1" }).Seq;
        var (ask, its) = (b.Take(b.Tester, b.Asks.First().Seq), b.Asks.Last().Seq);
        b.Take(b.Tester, its);
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal(("held", "timed_out"), (b.Outcome(held), b.Outcome(request)));   // taken: the ask's take-by time no longer runs, the request's own still does
        Assert.Equal((long?)its, b.Told(b.Tester, Kinds.Ended).Single().Message.Re);   // its ask ended with it, its taker told
        Assert.Equal(Verdict.Admitted, b.Ack(b.Tester, ask, Said("once")).Verdict);
        Assert.Equal("released", b.Outcome(held));
    }

    [Fact]
    public void A_held_message_no_taking_group_asks_is_refused()
    {
        var b = new Bench(asks: false);
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "other@1"));
        b.Group("watchers", [Kinds.Ask], watches: true);
        Assert.Equal(Verdict.Denied, b.Send(a, About(c, "other@1", "t")).Verdict);   // a watching group answers nothing
        Assert.Empty(b.Asks);
    }
}
