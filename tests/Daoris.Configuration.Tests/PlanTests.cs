using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Configuration.Tests;

/// <summary>The sessions' plans (note 39), with no bus: each step a plan takes, in its order, which a refused step stops.</summary>
public sealed class PlanTests
{
    static readonly Place Place = new("w", Repository: "r");

    /// <summary>The machine's settings by a word: `allow` or `false`, the builder's cell of the door `d`, and `env`, as `allow` with another variable, each
    /// with the queue `q` the builder serves; `none`, restricted with only the built-in doors.</summary>
    static SettingsFile[] Settings(string word) => [SettingsFile.Read(Host.Wiring.Core, word == "none" ? """{ "version": 1, "defaults": { "harness": "restricted" } }""" : $$"""
        { "version": 1, "doors": { "d": { "kind": "act.d@1", "is": "tool" } }, "queues": { "q": "work.q@1" },
          "roles": { "builder": { "doors": { "d": {{(word == "false" ? "false" : "\"allow\"")}} }, "env": { "A": "{{(word == "env" ? 2 : 1)}}" }, "queues": { "q": true } } } }
        """, Scope.Machine)];

    /// <summary>Each profile's word, by its hash.</summary>
    static readonly Dictionary<string, string> Named = new[] { "allow", "false", "none" }.ToDictionary(w => Profile.Resolve(Settings(w), Place, "builder").ProfileHash);

    long opened;

    /// <summary>The attempt a plan keeps, as its steps up to one refused are carried out, an open making the next consumer.</summary>
    void Carry(Dictionary<(string, double), Session> live, (string, double) key, Plan? plan)
    {
        foreach (var kept in plan?.Steps.TakeWhile(s => s is not Step.Join { Refused: not null }).OfType<Step.Keep>() ?? [])
            if (kept.Session is null) live.Remove(key);
            else live[key] = kept.Session with { Given = kept.Session.Given with { Consumer = kept.Session.Given.Consumer ?? ++opened } };
    }

    [Theory]
    [InlineData("prepare a, prepare b, end a, end b", "register:allow open join:q keep undo:allow | open join:q keep | end forget | end forget retire:allow")]
    [InlineData("prepare a, prepare a, late a", "register:allow open join:q keep undo:allow | keep | end forget retire:allow")]
    [InlineData("prepare a, accept a, late a, end b", "register:allow open join:q keep undo:allow | - | -")]
    [InlineData("settings none, prepare a, settings allow, end a", "register:none open keep undo:none | register:allow switch keep retire:none | end forget retire:allow")]
    [InlineData("prepare a, settings env", "register:allow open join:q keep undo:allow | switch keep")]
    [InlineData("prepare a, prepare b, settings false, settings false",
        "register:allow open join:q keep undo:allow | open join:q keep | register:false switch keep | switch keep retire:allow | - | -")]
    [InlineData("prepare a, settings false, prepare b, settings env",
        "register:allow open join:q keep undo:allow | register:false switch keep retire:allow | open join:q keep | register:allow switch keep | switch keep retire:false")]
    [InlineData("refuse q, prepare a", "register:allow open refuse keep undo:allow")]
    [InlineData("prepare b, refuse q, prepare a", "register:allow open join:q keep undo:allow | open refuse keep")]
    public void A_set_is_registered_before_the_act_that_makes_a_session_carry_it_where_none_live_does_and_retired_after_the_one_that_leaves_none_and_a_prepare_undoes_only_its_own(
        string steps, string planned)
    {
        var (live, queues, settings, plans) = (new Dictionary<(string, double), Session>(), new Dictionary<string, (string, string?)>(), "allow", new List<string>());
        foreach (var (verb, name) in steps.Split(", ").Select(s => (s.Split(' ')[0], s.Split(' ')[1])))
        {
            if (verb == "accept") live[(name, 1)].Accepted = true;
            if (verb == "refuse") queues[name] = ("work.q@1", $"queue {name} is not declared");
            if (verb == "settings") settings = name;
            foreach (var key in verb == "settings" ? live.Keys.ToList() : verb is "accept" or "refuse" ? [] : [(name, 1.0)])
            {
                var plan = verb switch
                {
                    "prepare" => Plans.Prepare(live, queues, key, ("builder", Place), name, Settings(settings), settings),
                    "end" => Plans.End(live, key, "released"),
                    "late" => Plans.Late(live, key),
                    _ => Plans.Switch(live, key, Settings(settings), settings),
                };
                plans.Add(plan is null ? "-" : string.Join(" ", plan.Steps.Select(step => step switch
                {
                    Step.Register r => $"register:{Named[r.Profile]}",
                    Step.Join j => j.Refused is null ? $"join:{j.Queue}" : "refuse",
                    Step.Keep k => k.Session is null ? "forget" : "keep",
                    Step.Retire r => $"retire:{Named[r.Profile]}",
                    _ => step.GetType().Name.ToLowerInvariant(),
                }).Concat(plan.Undo is { } undo ? [$"undo:{Named[undo]}"] : [])));
                Carry(live, key, plan);
            }
        }

        Assert.Equal(planned, string.Join(" | ", plans));
    }

    [Fact]
    public void A_prepare_opens_about_its_subject_with_the_sessions_attributes_a_switch_sets_them_whole_with_the_new_profile_and_a_given_change_keeps_what_is_given_now()
    {
        var (live, key) = (new Dictionary<(string, double), Session>(), ("a", 1.0));
        var open = Plans.Prepare(live, new Dictionary<string, (string, string?)>(), key, ("builder", Place), "subject", Settings("allow"), "allow");
        Carry(live, key, open);

        var (switched, updated) = (Plans.Switch(live, key, Settings("false"), "false")!, Plans.Switch(live, key, Settings("env"), "env")!);

        var attrs = Attrs.None.With("kind", "agent").With("role", "builder").With("place", Value.List(["workspaces/w", "repositories/r"])).With("session", "a");
        string Hash(string word) => Named.Single(n => n.Value == word).Key;
        Assert.Equal((new Step.Open(attrs.With("profile", Hash("allow")).With("revision", "allow"), "subject"),
            attrs.With("profile", Hash("false")).With("revision", "false")),
            (open.Steps.OfType<Step.Open>().Single(), switched.Steps.OfType<Step.Switch>().Single().Attrs));
        Assert.Equal(Value.Of("env"), updated.Steps.OfType<Step.Switch>().Single().Attrs["revision"]);
        var keep = updated.Steps.OfType<Step.Keep>().Single();
        Assert.Equal((live[key].Consumer, "2", "env"), (keep.Session!.Given.Consumer!.Value, keep.Session.Given.Env["A"], keep.Session.Given.Revision));
    }

    [Fact]
    public void Questions_include_concrete_offers_under_an_asking_rule_unless_denied_or_restricted()
    {
        var settings = SettingsFile.Read(Host.Wiring.Core, """
            { "version": 1, "doors": {
                "all": { "kind": "act.*", "is": "own" }, "send": { "kind": "act.send@1", "is": "tool" },
                "stop": { "kind": "act.stop@1", "is": "tool" }, "deny": { "kind": "act.st*", "is": "own" } },
              "defaults": { "doors": { "all": "ask", "stop": "ask", "deny": false } },
              "roles": { "limited": { "harness": "restricted" } } }
            """, Scope.Machine);
        string[] Questions(string role)
        {
            var profile = Profile.Resolve([settings], Place, role);
            return Plans.Preview(Given.Of(null, profile, "r"), profile, role, Place, Host.Wiring.Core).Asking!;
        }

        Assert.Equal(["hand_back", "send"], Questions("builder"));
        Assert.Empty(Questions("limited"));
    }

    /// <summary>The settings asks are put under: the door `k` asked, and the reviewer restricted.</summary>
    static readonly SettingsFile[] Asks = [SettingsFile.Read(Host.Wiring.Core, """
        { "version": 1, "doors": { "k": { "kind": "act.k@1", "is": "mcp" } }, "defaults": { "doors": { "k": "ask" } }, "roles": { "reviewer": { "harness": "restricted" } } }
        """, Scope.Machine)];

    /// <summary>What an ask of the kernel's reached, its body as given, with the builder's session `a` live as consumer 1, its set's first rule 100, and the
    /// reviewer's `b` as consumer 2.</summary>
    Asking Ask(string ask)
    {
        var live = new Dictionary<(string, double), Session>();
        foreach (var (name, role) in new[] { ("a", "builder"), ("b", "reviewer") })
            Carry(live, (name, 1), Plans.Prepare(live, new Dictionary<string, (string, string?)>(), (name, 1), (role, Place), name, Asks, "r"));
        var sets = new Dictionary<string, (long, ImmutableArray<string>)> { [live[("a", 1)].Profile] = (100, ["k"]) };
        return Plans.Ask(Host.Wiring.Core, live, sets, Asks, JsonNode.Parse(ask)!);
    }

    [Theory]
    [InlineData("""{ "asked": [{ "rule": 100, "level": 1 }], "lacking": [] }""", "a k machine workspaces/w repositories/r")]
    [InlineData("""{ "asked": [], "lacking": [9, 1] }""", "a - -")]
    [InlineData("""{ "asked": [{ "rule": 101, "level": 1 }], "lacking": [] }""", "a - -")]
    [InlineData("""{ "asked": [{ "rule": 100, "level": 9 }], "lacking": [] }""", "- - -")]
    [InlineData("""{ "asked": [{ "rule": 100, "level": 2 }], "lacking": [] }""", "b - - " + Plans.Never)]
    public void An_ask_reaches_the_session_of_a_level_it_names_a_helpers_its_sessions_and_the_doors_by_its_rules_places_offered_each_scope_a_grant_would_allow_at_and_a_restricted_ones_refused_at_once(
        string ask, string reached)
    {
        var asked = Ask(ask);

        static string Words(IEnumerable<string> words) => words.Any() ? string.Join(" ", words) : "-";
        Assert.Equal(reached, string.Join(" ", new[] { (asked.Session?.Attrs["session"] as Value.Text)?.V ?? "-", Words(asked.Doors),
            Words(asked.Offered.Select(s => s.Name)), asked.Refused }.OfType<string>()));
    }

    [Fact]
    public void An_always_plan_cannot_grant_a_different_type_of_door_under_the_same_name()
    {
        var asked = Ask("""{ "asked": [{ "rule": 100, "level": 1 }], "lacking": [] }""");
        var changed = SettingsFile.Read(Host.Wiring.Core, """
            { "version": 1, "doors": { "k": { "kind": "act.k@1", "is": "tool" } }, "defaults": { "doors": { "k": "ask" } } }
            """, Scope.Machine);
        var said = new Message("config.answer@1", "window") { Attrs = Attrs.None.With("answer", "always").With("scope", "machine") };
        Assert.Null(Plans.Answered(Host.Wiring.Core, asked, [changed], new(0, new Stored(0, null, default, said), null, null, null)).Grant);
    }

    [Fact]
    public void An_unoffered_scope_reduces_to_once_and_a_timeout_returns_the_take_at_its_deadline()
    {
        var asked = Ask("""{ "asked": [{ "rule": 100, "level": 1 }], "lacking": [] }""");
        var said = new Message("config.answer@1", "window") { Attrs = Attrs.None.With("answer", "always").With("scope", "rooms/m") };
        Assert.Equal(new Resolution("once", $"{Plans.Overridden} at rooms/m"),
            Plans.Answered(Host.Wiring.Core, asked, Asks, new(0, new Stored(0, null, default, said), null, null, null)));
        Assert.Equal(new Resolution(null, Now: false), Plans.Answered(Host.Wiring.Core, asked, Asks, new(0, null, Kinds.TimedOut, null, null)));
    }
}
