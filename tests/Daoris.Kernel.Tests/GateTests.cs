using System.Collections.Immutable;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class GateTests
{
    [Theory]
    [InlineData("act.plugin.*@1", "act.*.pick@?", true)]
    [InlineData("act.plugin.*@1", "act.own.*@1", false)]
    [InlineData("a*b", "a*c", false)]
    [InlineData("a*b?", "ab*", true)]
    public void Subscriptions_compete_only_when_they_can_read_a_common_kind(string first, string second, bool overlap)
    {
        Assert.Equal(overlap, Glob.Overlap(first, second));
        Assert.Equal(overlap, Glob.Overlap(second, first));
    }

    static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    static long next;

    static Condition C(Effect effect, string kind = "tool.shell@1", params Test[] when) => new(++next, effect, new Match(kind, [.. when]));

    static Test Id(long id) => new("consumer.id", Op.Eq, Value.Of(id));

    static Consumer P(long id, params string[] roles) => new(id, null, Attrs.None.With("team", "core").With("roles", Value.List(roles)), Now);

    static Request R(Attrs? attrs = null, params Consumer[] chain) =>
        new([.. chain.Length == 0 ? [P(7)] : chain], "tool.shell@1", "task-1", attrs ?? Attrs.None, Now);

    static Decision Decide(Request r, Condition[] stored, Condition[]? firm = null, Dictionary<long, Consumer[]>? chains = null) =>
        Gate.Decide(r, new Authority(new(firm ?? []), new(stored), id => chains is not null && chains.TryGetValue(id, out var c) ? [.. c] : []));

    [Fact]
    public void What_the_charter_allows_no_stored_rule_takes_away_and_its_deny_wins()
    {
        var firm = C(Effect.Allow, "*", Id(7));
        Assert.Equal(Judged.Allowed, Decide(R(), [C(Effect.Deny)], [firm]).Judged);
        Assert.Equal(Judged.Denied, Decide(R(), [], [firm, C(Effect.Deny)]).Judged);
    }

    [Fact]
    public void Overlapping_setters_none_of_whom_holds_the_act_allow_nothing()
    {
        var chains = Enumerable.Range(20, 4).ToDictionary(id => (long)id, id => new[] { P(id) });
        var rules = chains.Keys.SelectMany(by => chains.Keys.Select(of => C(Effect.Allow, "tool.shell@1", Id(of)) with { SetBy = by }));
        Assert.Equal(Judged.Asked, Decide(R(null, P(20)), [.. rules], chains: chains).Judged);
    }

    [Fact]
    public void Nothing_allowing_is_asked_for_the_level_it_lacks()
    {
        var d = Decide(R(), []);
        Assert.Equal((Judged.Asked, 7L, 0), (d.Judged, d.Ask!.Lacking.Single(), d.Ask.Rules.Length));
    }

    [Fact]
    public void A_deny_wins_over_an_allow_and_an_ask()
    {
        var deny = C(Effect.Deny);
        var d = Decide(R(), [C(Effect.Allow), C(Effect.Ask), deny]);
        Assert.Equal((Judged.Denied, deny.Id), (d.Judged, d.By.Single()));
    }

    [Fact]
    public void One_ask_lists_every_rule_asked_and_the_strictest_wait_holds()
    {
        var a = C(Effect.Ask) with { AskFor = TimeSpan.FromHours(1) };
        var b = C(Effect.Ask) with { AskFor = TimeSpan.FromMinutes(5) };
        var own = C(Effect.Ask);
        var d = Decide(R(), [C(Effect.Allow), a, b, own]);
        Assert.Equal((Judged.Asked, $"{a.Id}@7 {b.Id}@7 {own.Id}@7"), (d.Judged, string.Join(' ', d.Ask!.Rules.Select(p => $"{p.Rule}@{p.Level}"))));
        Assert.Equal(TimeSpan.FromMinutes(5), d.AskFor);
    }

    [Fact]
    public void A_grant_answering_an_ask_discharges_it_and_allows_nothing()
    {
        var ask = C(Effect.Ask);
        var grant = C(Effect.Allow, "tool.shell@1", Id(7)) with { Answers = ask.Id };
        Assert.Equal(Judged.Allowed, Decide(R(), [ask, grant, C(Effect.Allow)]).Judged);
        Assert.Equal(Judged.Asked, Decide(R(null, P(8)), [ask, grant, C(Effect.Allow)]).Judged);   // granted to 7, not to 8
        Assert.Equal((0, 7L), (Decide(R(), [ask, grant]).Ask!.Rules.Length, Decide(R(), [ask, grant]).Ask!.Lacking.Single()));   // discharged, and still nothing allows
    }

    [Fact]
    public void Every_level_needs_its_own_allow_and_a_deny_at_any_level_stops()
    {
        var (helper, parent) = (P(9), P(7, "builder"));
        var builders = C(Effect.Allow, "tool.shell@1", new Test("consumer.roles", Op.Has, Value.Of("builder")));
        Assert.Equal(9, Decide(R(null, helper, parent), [builders]).Ask!.Lacking.Single());   // the helper is no builder
        Assert.Equal(Judged.Allowed, Decide(R(null, helper, parent), [C(Effect.Allow)]).Judged);
        Assert.Equal(Judged.Denied, Decide(R(null, helper, parent), [C(Effect.Allow), C(Effect.Deny, "tool.shell@1", Id(9))]).Judged);
    }

    [Fact]
    public void An_allow_counts_as_far_as_its_setter_holds_the_act()
    {
        var granted = C(Effect.Allow, "tool.shell@1", Id(7)) with { SetBy = 20 };
        var chains = new Dictionary<long, Consumer[]> { [20] = [P(20)], [21] = [P(21)] };
        Assert.Equal(Judged.Asked, Decide(R(), [granted], chains: chains).Judged);                          // 20 holds nothing
        Assert.Equal(Judged.Allowed, Decide(R(), [granted], [C(Effect.Allow, "*", Id(20))], chains: chains).Judged);
        var each = C(Effect.Allow, "tool.shell@1", Id(20)) with { SetBy = 21 };
        var other = C(Effect.Allow, "tool.shell@1", Id(21)) with { SetBy = 20 };
        Assert.Equal(Judged.Asked, Decide(R(), [granted, each, other], chains: chains).Judged);               // a circle holds nothing
    }

    [Fact]
    public void An_error_never_allows_and_makes_a_deny_match_and_a_missing_attribute_matches_nothing()
    {
        var size = new Test("msg.size", Op.Lt, Value.Of(5));
        Assert.Equal(Judged.Allowed, Decide(R(), [C(Effect.Allow), C(Effect.Deny, "tool.shell@1", size)]).Judged);   // no size: the deny does not hold
        size = new Test("msg.subject", Op.Lt, Value.Of(5));   // a text compared as a number: not evaluated
        Assert.Equal(Judged.Asked, Decide(R(), [C(Effect.Allow, "tool.shell@1", size)]).Judged);
        var d = Decide(R(), [C(Effect.Allow), C(Effect.Deny, "tool.shell@1", size)]);
        Assert.Equal(Judged.Denied, d.Judged);
        Assert.NotEmpty(d.Errors);
    }

    [Fact]
    public void An_expired_rule_is_not_in_force() =>
        Assert.Equal(Judged.Asked, Decide(R(), [C(Effect.Allow) with { Expires = Now }]).Judged);

    [Fact]
    public void The_tests_read_consumer_message_and_time()
    {
        var attrs = Attrs.None.With("path", "src/app").With("size", 3);
        var r = R(attrs, P(7));
        bool? T(string path, Op op, Value? literal = null, string? other = null) => Gate.Test(new Test(path, op, literal, other), r, r.Chain[0]);
        Assert.True(T("msg.path", Op.Glob, Value.Of("src/*")));
        Assert.True(T("msg.size", Op.Le, Value.Of(3)));
        Assert.True(T("consumer.team", Op.In, Value.List("core", "docs")));
        Assert.True(T("consumer.id", Op.Eq, Value.Of(7)));
        Assert.True(T("msg.kind", Op.Glob, Value.Of("tool.*")));
        Assert.True(T("msg.subject", Op.Ne, Value.Of("task-2")));
        Assert.True(T("now", Op.Ge, Value.Of(Now.ToUnixTimeMilliseconds())));
        Assert.False(T("msg.missing", Op.Exists));
        Assert.Null(T("msg.size", Op.Eq, Value.Of("3")));   // a text is not a number: not evaluated, never coerced
        Assert.True(T("msg.subject", Op.Eq, null, "msg.subject"));
        Assert.False(T("msg.about", Op.Exists));
        var about = r with { About = 9 };
        Assert.True(Gate.Test(new Test("msg.about", Op.Eq, Value.Of(9)), about, about.Chain[0]));
    }

    [Fact]
    public void A_rule_is_validated_before_it_is_in_force()
    {
        Assert.Empty(Gate.Validate(C(Effect.Ask) with { AskFor = TimeSpan.FromMinutes(5) }));
        Assert.NotEmpty(Gate.Validate(C(Effect.Allow) with { AskFor = TimeSpan.FromMinutes(5) }));
        Assert.NotEmpty(Gate.Validate(C(Effect.Ask) with { AskFor = TimeSpan.Zero }));
        Assert.NotEmpty(Gate.Validate(C(Effect.Deny) with { Answers = 3 }));
        Assert.NotEmpty(Gate.Validate(C(Effect.Allow, "tool.shell@1", new Test("who", Op.Eq, Value.Of("x")))));
        Assert.NotEmpty(Gate.Validate(C(Effect.Allow, "tool.shell@1", new Test("msg.size", Op.Lt, Value.Of("5")))));
        Assert.NotEmpty(Gate.Validate(C(Effect.Allow, "tool.shell@1", new Test("msg.size", Op.Exists, Value.Of(1)))));
    }

    [Theory]
    [InlineData("""{"effect":"0","match":{"kind":"*","when":[]}}""")]
    [InlineData("""{"effect":"Allow","match":{"kind":"*","when":[{"path":"msg.a","op":"7","literal":"x"}]}}""")]
    [InlineData("""{"effect":"Allow"}""")]
    [InlineData("""[1,2]""")]
    public void A_rule_a_sender_wrote_reads_by_names_only(string json) => Assert.Throws<FormatException>(() => Rules.FromJson(json, 1));

    [Fact]
    public void Rules_by_kind_find_the_exact_and_the_globbed()
    {
        var exact = C(Effect.Allow);
        var globbed = C(Effect.Allow, "tool.*");
        var other = C(Effect.Allow, "note@1");
        Assert.Equal(ImmutableHashSet.Create(exact.Id, globbed.Id), new Conditions([exact, globbed, other]).For("tool.shell@1").Select(c => c.Id).ToImmutableHashSet());
    }
}
