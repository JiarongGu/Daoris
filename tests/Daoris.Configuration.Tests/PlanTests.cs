using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Configuration.Tests;

/// <summary>Permission previews and ask decisions without a bus (note 39).</summary>
public sealed class PlanTests
{
    static readonly Place Place = new("w", Repository: "r");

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

        Assert.Equal(["ask", "hand_back", "helper.start", "read_source", "reassign", "send"], Questions("builder"));
        Assert.Empty(Questions("limited"));
    }

    [Fact]
    public void A_restricted_role_is_refused_every_act_of_the_providers_own_and_a_full_one_is_asked_only_where_its_rule_says()
    {
        var settings = SettingsFile.Read(Host.Wiring.Core, """
            { "version": 1, "doors": { "run": { "kind": "act.own.run@1", "is": "own" } },
              "defaults": { "harness": "full", "doors": { "run": "ask" } }, "roles": { "limited": { "harness": "restricted" } } }
            """, Scope.Machine);
        OwnRules Own(string role) => Plans.ForRun(null, Profile.Resolve([settings], Place, role), "r", role, Place, Host.Wiring.Core).Own;

        Assert.Equal(OwnRules.Free.With(Cell.Ask, ActClass.Run), Own("builder"));
        Assert.Equal(OwnRules.None, Own("limited"));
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
        foreach (var (id, role, consumer) in new[] { ("a", "builder", 1), ("b", "reviewer", 2) })
        {
            var profile = Profile.Resolve(Asks, Place, role);
            var given = Plans.ForRun(consumer, profile, "r", role, Place, Host.Wiring.Core);
            live[(id, 1)] = new Session(role, Place, Plans.Agent(given, id, role, Place), given, profile.Selected).WithRules(profile);
        }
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
        Assert.Null(Plans.Answered(Host.Wiring.Core, asked, [changed], StringComparer.Ordinal, new(0, new Stored(0, null, default, said), null, null, null)).Grant);
    }

    [Fact]
    public void An_unoffered_scope_reduces_to_once_and_a_timeout_returns_the_take_at_its_deadline()
    {
        var asked = Ask("""{ "asked": [{ "rule": 100, "level": 1 }], "lacking": [] }""");
        var said = new Message("config.answer@1", "window") { Attrs = Attrs.None.With("answer", "always").With("scope", "rooms/m") };
        Assert.Equal(new Resolution("once", $"{Plans.Overridden} at rooms/m"),
            Plans.Answered(Host.Wiring.Core, asked, Asks, StringComparer.Ordinal, new(0, new Stored(0, null, default, said), null, null, null)));
        Assert.Equal(new Resolution(null, Now: false), Plans.Answered(Host.Wiring.Core, asked, Asks, StringComparer.Ordinal, new(0, null, Kinds.TimedOut, null, null)));
    }
}
