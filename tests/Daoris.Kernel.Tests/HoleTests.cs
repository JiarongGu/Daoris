using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>Review 1's five holes in power (design 53, trial 1). Each was first written against the kernel before the change, and failed there.</summary>
public sealed class HoleTests
{
    static Message Note(long to, string subject = "task-1") => About(to, "note@1", subject);

    [Fact]
    public void A_sender_allows_itself_no_more_than_it_holds()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister));
        b.Register(a, "mine", Rule(Effect.Allow, "note@1"));
        Assert.Equal(Verdict.Held, b.Send(a, Note(c)).Verdict);
    }

    [Fact]
    public void A_set_of_rules_is_replaced_only_by_whoever_set_it()
    {
        var b = new Bench();
        var a = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRegister), Rule(Effect.Allow, "note@1"));
        b.Register(a, "policy", Rule(Effect.Deny, "other@1"));
        Assert.Equal(2, b.S.Conditions.All.Count(x => x.Origin == "policy" && x.Effect == Effect.Allow));
    }

    [Fact]
    public void A_sender_retires_only_its_own_rules_and_those_below_it()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, Kinds.ConditionRetire), Rule(Effect.Allow, Kinds.ConditionRegister));
        b.Send(c, Note(a));
        b.Answer(b.Tester, b.Asks.Single().Seq, "always");
        var grant = b.S.Conditions.All.Single(x => x.Origin!.StartsWith("answer/", StringComparison.Ordinal));
        Assert.Equal(Verdict.Denied, b.Send(a, Verb(Kinds.ConditionRetire, new { id = grant.Id })).Verdict);
        b.Register(a, "mine", Rule(Effect.Deny, "other@1"));
        var mine = b.S.Conditions.All.Single(x => x.SetBy == a);
        Assert.Equal(Verdict.Delivered, b.Send(b.Tester, Verb(Kinds.ConditionRetire, new { id = mine.Id })).Verdict);   // a descends from the tester
    }
}
