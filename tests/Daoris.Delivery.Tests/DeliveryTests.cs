using System.Reflection;
using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

public class DeliveryTests
{
    [Fact]
    public void A_landing_row_is_headed_by_its_attempt_and_commit_names_its_session_by_Subject_and_stays_where_it_began()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Land("r", "main");
        var first = new Candidate("abcdef0123", "tree", "change");
        var landing = LandingState.Of([(t, taken), (t.AddMinutes(1), new Submitted(first)), (t.AddMinutes(5), new Submitted(first with { Commit = "fedcba9876" }))], _ => null);

        var row = DeliveryRows.Describe("landing-1", landing, Judgement.Of(landing, [new("checks")]), 0, []);

        Assert.Equal(("landing-1", "delivery.landing.title", "2", "fedcba9"), (row.Subject, row.Title.Words!.Key, row.Title.Words.Args!["attempt"], row.Detail!.Words!.Args!["commit"]));
        Assert.Equal(t.AddMinutes(1), row.Since);   // when its first candidate came: a step moves what it waits on, never where the landing stands in the story
        Assert.Equal(t.AddMinutes(5), row.Evidence.AsOf);
    }

    [Fact]
    public void The_judge_reads_the_facts_by_table()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Land("r", "main");
        var candidate = new Candidate("abc", "tree", "change");
        (DateTimeOffset, LandingFact) At(int minutes, LandingFact fact) => (t.AddMinutes(minutes), fact);
        var requests = new Requests();
        Waiting Judge(Need[] requirements, params (DateTimeOffset, LandingFact)[] facts) => Judgement.Of(LandingState.Of(facts, requests.Of), requirements);

        Assert.Equal((Step.Prove, "code", t), Tuple(Judge([], At(0, taken))));   // a Land with no candidate yet (a kill between the two facts): the commit comes again
        Assert.Equal((Step.Land, "code", t.AddMinutes(1)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)))));
        Assert.Equal((Step.Prove, "requirement:checks", t.AddMinutes(1)), Tuple(Judge([new("checks"), new("reader", true)], At(0, taken), At(1, new Submitted(candidate)))));
        var said = requests.End(requests.Ask("supervisor", "abc", "review"), Outcome.Pass, t.AddMinutes(2));
        Assert.True(LandingState.Of([At(0, taken), At(1, new Submitted(candidate)), At(2, said), At(3, new Submitted(candidate with { Commit = "def", Tree = "tree2" }))], requests.Of).Passes(new Need("supervisor", Review: true)));   // a review of any name is of the change: a merge that moves the tree keeps its yes
        Assert.Equal("delivery.requirement.review", DeliveryWords.Requirement(new Need("supervisor", Review: true)).Key);   // a role's review is worded as a review, never as a gate
        var pass = requests.End(requests.Ask("checks", "abc", key: "tree"), Outcome.Pass, t.AddMinutes(2));
        Assert.Equal((Step.Prove, "requirement:reader", t.AddMinutes(2)), Tuple(Judge([new("checks"), new("reader", true)], At(0, taken), At(1, new Submitted(candidate)), At(2, pass))));
        var ask = requests.Ask("checks", "abc", key: "tree", deadline: t.AddMinutes(16));
        Assert.Equal(new Waiting(Step.Prove, "requirement:checks", t.AddMinutes(2), t.AddMinutes(16)), Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate)), At(2, ask)));
        Assert.Equal(new Waiting(Step.Red, "", t.AddMinutes(3), null),   // a red ends the act for that candidate; the next commit is judged in the same log
            Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate)), At(2, ask), At(3, new Red("checks", "why", "abc"))));
        Waiting Retry(int streak) => Judge([new("checks")], [At(0, taken), At(1, new Submitted(candidate)), .. Enumerable.Range(0, streak).Select(i => At(2 + 2 * i, requests.End(requests.Ask("checks", "abc", key: "tree"), Outcome.Broken, t.AddMinutes(3 + 2 * i))))]);
        Assert.Equal([1, 4, 16], new[] { 1, 2, 3 }.Select(s => (Retry(s).Deadline!.Value - Retry(s).Since).TotalMinutes));   // asked again after these minutes
        Assert.Null(Retry(4).Deadline);   // and then it counts as refused
        Assert.Equal(Step.Prove, Judge([new("checks")], At(0, taken), At(1, new Submitted(candidate with { Commit = "def" })), At(2, new Red("checks", "late", "abc"))).Step);   // a red for an earlier candidate is ignored
        var blocked = new Blocked(Step.Land, "conflict", "clash", ["a.txt"]);
        Assert.Equal((Step.Land, "conflict", t.AddMinutes(2)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(2, blocked))));
        Assert.Equal((Step.Done, "", t.AddMinutes(3)), Tuple(Judge([], At(0, taken), At(1, new Submitted(candidate)), At(2, blocked), At(3, new Landed("w")))));
        Assert.Equal((Step.Stopped, "", t.AddMinutes(2)), Tuple(Judge([], At(0, taken), At(2, new Stopped("why")))));

        static (Step, string, DateTimeOffset) Tuple(Waiting w) => (w.Step, w.On, w.Since);
    }

    [Fact]
    public void A_declaration_is_read_with_defaults_where_it_is_absent()
    {
        var none = Declaration.Parse(null);
        Assert.Equal(("main", false, 0, 0), (none.Line, none.Push, none.Checks.Count, none.Requirements.Count));
        var full = Declaration.Parse("""
            { "checks": [ { "name": "checks", "run": "node tools/rebuild-checks.ts", "minutes": 15 }, { "name": "reader", "role": "reader", "minutes": 20 } ],
              "delivery": { "line": "release", "push": true } }
            """);
        Assert.Equal(("release", true), (full.Line, full.Push));
        Assert.Equal([new Check("checks", "node tools/rebuild-checks.ts", null, 15), new Check("reader", null, "reader", 20)], full.Checks);
        Assert.Equal([new Need("checks"), new Need("reader", Review: true)], full.Requirements);
    }

    [Theory]
    [InlineData("""{ "gates": [ { "name": "checks", "run": "node t.ts" } ] }""", "daoris apply")]
    [InlineData("""{ "delivery": { "readers": { "families": ["openai"] } } }""", "daoris apply")]
    [InlineData("""{ "checks": [ { "name": "x", "run": "node t.ts", "role": "reader" } ] }""", "exactly one of run and role")]
    [InlineData("""{ "checks": [ { "name": "x" } ] }""", "exactly one of run and role")]
    [InlineData("""{ "checks": [ { "name": "x", "run": "a" }, { "name": "x", "role": "reader" } ] }""", "declared twice")]
    [InlineData("""{ "checks": [ null ] }""", "a check is empty")]
    public void A_declaration_in_the_old_form_or_with_a_check_that_is_neither_a_command_nor_a_role_is_refused_in_one_sentence(string json, string said)
    {
        var refused = Assert.Throws<DeclarationRefused>(() => Declaration.Parse(json));
        Assert.Contains(said, refused.Message);
    }

    [Fact]
    public void Every_word_the_unit_names_is_in_the_catalogue_in_both_languages_and_no_other()
    {
        var assembly = typeof(Delivery).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        var named = typeof(DeliveryWords).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(named, catalogue.Keys.Order());
        foreach (var (key, texts) in catalogue)
        {
            Assert.Equal(["en", "zh"], texts.Keys.Order());
            Assert.Contains(texts["zh"], c => c >= 0x4e00 && c <= 0x9fff);
            Assert.False(string.IsNullOrWhiteSpace(texts["en"]), key);
        }
    }
}
