using System.Collections.Immutable;
using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The end-of-phase review's findings (design 53, review 2, with Codex's wide review), each written to fail before its fix.</summary>
public sealed class ReviewTwoTests
{
    static Message Note(long to, string subject = "task-1") => new("note@1", Boxes.Of(to), subject);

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
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "note@1") with { Holder = b.OwnerBox });
        var helper = b.Start(from: parent);
        b.Send(parent, Note(parent));
        b.Send(b.Owner, Answer(b.To(b.OwnerBox, Kinds.Ask).Single().Seq, "always"));
        Assert.Equal(Verdict.Delivered, b.Send(parent, Note(parent)).Verdict);
        Assert.Equal(Verdict.Held, b.Send(helper, Note(parent)).Verdict);   // the parent's answer is not the helper's
        var deny = Rule(Effect.Deny, "*");
        Assert.Equal(Verdict.Denied, b.Send(b.Owner, Answer(b.To(b.OwnerBox, Kinds.Ask).Last().Seq, "always", deny)).Verdict);
    }

    [Fact]
    public void An_allow_counts_no_longer_once_its_setter_ends()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Allow, "note@1", "*", new Test("principal.id", Op.Eq, Value.Of(a))));
        b.Register(a, "mine", Rule(Effect.Allow, "note@1", "*", new Test("principal.id", Op.Eq, Value.Of(c))));
        Assert.Equal(Verdict.Delivered, b.Send(c, Note(c)).Verdict);
        b.Send(b.Owner, Verb(Kinds.PrincipalEnd, new { principal = a }));
        Assert.Equal(Verdict.Held, b.Send(c, Note(c)).Verdict);
    }

    [Fact]
    public void Overlapping_setters_are_each_walked_once()
    {
        var setters = Enumerable.Range(20, 4).Select(id => (long)id).ToArray();
        var rules = setters.SelectMany(by => setters.Select(of =>
            new Condition(by * 100 + of, Effect.Allow, new Match("tool.shell@1", "*", [new Test("principal.id", Op.Eq, Value.Of(of))])) { SetBy = by })).ToList();
        var calls = 0;
        var chains = setters.ToDictionary(id => id, id => new Principal(id, null, null, null, Attrs.None, DateTimeOffset.UnixEpoch));
        var request = new Request([chains[20]], "tool.shell@1", "shell", "t", Attrs.None, DateTimeOffset.UnixEpoch);
        var d = Gate.Decide(request, new Authority(Conditions.None, new(rules), "principal/1", id => { calls++; return [chains[id]]; }));
        Assert.Equal(Judged.Asked, d.Judged);   // none of them holds it to begin with
        Assert.True(calls <= setters.Length * 2, $"{calls} walks");
    }

    [Fact]
    public void A_charter_rule_keeps_its_identity_by_what_it_says_not_where_it_stands()
    {
        var b = new Bench();
        var a = b.Start(name: "a");
        var reviewers = Rule(Effect.Ask, "note@1") with { Holder = b.OwnerBox };
        var first = Bench.Charter with { Rules = [.. Bench.Charter.Rules, reviewers] };
        b.All.Add(Core.Open(b.S, first, b.Now));
        b.Policy(Rule(Effect.Allow, "note@1"));
        b.Send(a, Note(a));
        b.Send(b.Owner, Answer(b.To(b.OwnerBox, Kinds.Ask).Single().Seq, "always"));
        Assert.Equal(Verdict.Delivered, b.Send(a, Note(a)).Verdict);   // answered at every level the ask stood at
        var other = Bench.Charter with { Rules = [.. Bench.Charter.Rules, reviewers with { Match = reviewers.Match with { To = "principal/*" } }] };
        b.All.Add(Core.Open(b.S, other, b.Now));
        Assert.Equal(Verdict.Held, b.Send(a, Note(a)).Verdict);   // a different ask in the same place is asked anew
    }

    [Fact]
    public void A_kernel_verb_is_never_confidential()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.PrincipalCreate, new { name = "x" }) with { Access = ImmutableArray.Create(Boxes.Of(a)) }).Verdict);
    }

    [Fact]
    public void An_approval_covers_what_was_asked_and_a_new_ask_is_put_at_release_and_at_firing()
    {
        var b = new Bench();
        var (a, c, reviewer) = (b.Start(), b.Start(), b.Start());
        b.Bind("reviewers", reviewer);
        var timer = b.Send(a, Note(c) with { NotBefore = b.Now.AddMinutes(10) });
        b.Send(b.Owner, Answer(b.To(b.OwnerBox, Kinds.Ask).Single().Seq, "once"));
        b.Policy(Rule(Effect.Allow, Kinds.AddressBind), Rule(Effect.Ask, "note@1") with { Holder = "reviewers" });
        b.Pass(TimeSpan.FromMinutes(10));
        Assert.Equal("held", b.Outcome(timer.Seq));
        Assert.Single(b.To("reviewers", Kinds.Ask));
        Assert.Single(b.To(b.OwnerBox, Kinds.Ask));   // what the owner approved is not asked again
    }

    [Fact]
    public void Only_the_holder_takes_a_request_and_no_one_takes_an_ask()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        b.Send(b.Owner, Verb(Kinds.AddressBind, new { name = "window", holder = b.OwnerBox, observes = new { kind = "*" } }));
        var act = b.Send(a, Request(c, b.Now.AddHours(1)));
        Assert.Equal(Verdict.Denied, Begin(b, b.Owner, "window", act.Seq).Verdict);   // the observer's copy is not the act
        var ask = b.Send(a, Note(c, "t2") with { Kind = "other@1" });
        Assert.Equal(Verdict.Held, ask.Verdict);
        var put = b.To(b.OwnerBox, Kinds.Ask).Single();
        Assert.Equal(Verdict.Denied, Begin(b, b.Owner, b.OwnerBox, put.Seq).Verdict);   // an ask is answered, never taken
        Assert.Equal(Verdict.Delivered, Begin(b, c, Boxes.Of(c), act.Seq).Verdict);
    }

    static Sent Begin(Bench b, long by, string reader, long seq)
    {
        var o = Core.Step(b.S, new Command.Begin(by, reader, seq), b.Now);
        b.All.Add(o.Changes);
        return o.Sent!;
    }

    [Fact]
    public void A_reply_ends_its_request_and_opens_none()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var ask = b.Send(a, Request(c, b.Now.AddHours(1)));
        var sneaky = new Message("other@1", Boxes.Of(a), "task-1") { ReplyTo = ask.Seq, Request = true, Deadline = b.Now.AddHours(1) };
        Assert.Equal(Verdict.Denied, b.Send(c, sneaky).Verdict);
    }

    [Fact]
    public void A_deadline_holds_at_every_door_not_only_at_the_tick()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"));
        var ask = b.Send(a, Request(c, b.Now.AddMinutes(1)));
        b.Now = b.Now.AddMinutes(2);   // no tick yet
        Assert.Equal("late", b.Outcome(b.Send(c, new Message("done@1", Boxes.Of(a), "task-1") { ReplyTo = ask.Seq }).Seq));
        Assert.Equal(Verdict.Denied, b.Send(a, Request(c, b.Now.AddMinutes(1)) with { NotBefore = b.Now.AddMinutes(5) }).Verdict);
    }

    [Fact]
    public void A_taken_request_that_ends_is_owed_no_more()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "note@1"));
        var act = b.Send(a, Request(c, b.Now.AddMinutes(1)));
        Begin(b, c, Boxes.Of(c), act.Seq);
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.DoesNotContain(act.Seq, b.Owed(Boxes.Of(c)));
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
        Assert.Equal(Verdict.Delivered, b.Send(r2, new Message("done@1", Boxes.Of(a), "task-1") { ReplyTo = ask.Seq }).Verdict);
    }

    [Fact]
    public void Names_and_boxes_are_exact_and_an_ask_goes_only_to_a_reader()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start(name: "c"));
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "other@1") with { Holder = "edits" });
        Assert.Equal(Verdict.NoAddress, b.Send(a, new Message("note@1", $"principal/0{c}", "t")).Verdict);
        b.Send(b.Owner, Verb(Kinds.AddressBind, new { name = "edits", holder = Boxes.Of(a), sink = true }));
        Assert.Equal(Verdict.Denied, b.Send(a, new Message("other@1", Boxes.Of(c), "t")).Verdict);   // a sink reads nothing, so it answers nothing
        b.Send(b.Owner, Verb(Kinds.PrincipalEnd, new { principal = c }));
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.PrincipalCreate, new { name = "c" })).Verdict);   // a name is its maker's to bring back
    }

    [Fact]
    public void Malformed_input_is_refused_and_written_safely()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Attrs = Attrs.None.With("size", double.NaN) }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Note(a) with { Body = "sk", Access = ImmutableArray.Create(Boxes.Of(a)), Text = "sk-xyz" }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel") { Body = """{"origin":"x","conditions":[42]}""" }).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.PrincipalAttrs, new { principal = a, attrs = new { tags = new[] { "x", null } } })).Verdict);
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);   // nothing malformed reaches the record
        Assert.DoesNotContain(b.All.Messages, m => m.Message.Text == "sk-xyz");
    }
}
