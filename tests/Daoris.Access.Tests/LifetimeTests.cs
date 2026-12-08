using Daoris.Kernel;
using Xunit;

namespace Daoris.Access.Tests;

/// <summary>How long a permission lasts (29-lifetimes.md): a rule's `Until` and `Session` are read at the act by the one filter every list is made through; a dead rule is swept at the next rule write with a fact; a
/// grant's end is bounded like the grant itself; a candidate rule is tried against the call before a card offers it.</summary>
public sealed class LifetimeTests : IDisposable
{
    static readonly CancellationToken Ct = CancellationToken.None;
    const string Repo = "machine/ws/repo";
    readonly Scratch s = new();
    readonly FakeClock clock = new();

    public void Dispose() => s.Dispose();

    static Rule Allow(string role, string act, string place, DateTimeOffset? until = null, string? session = null, string? pattern = null) =>
        new(role, act, pattern, place, null, Effect.Allow, null, default, "", Until: until, Session: session);

    Decision Configure(Gate gate, string? session = null) => gate.Decide(Act.Of(Acts.Configure, Repo, "a", "assistant", session: session));

    int Facts(string log, string type) => File.ReadAllLines(Path.Combine(s.Path, log + ".jsonl")).Count(l => l.Contains($"\"{type}\""));

    Actor Agent(string role, string? session = null) => s.Actors.Mint(ActorKind.Agent, null, new ActorScope(role, Session: session));

    static async Task<Refusal> Refused(Task write) => (await Assert.ThrowsAsync<AccessRefusedException>(() => write)).Reason;

    [Fact]
    public async Task A_timed_allow_decides_before_its_end_and_not_from_it_on_is_gone_from_the_standing_rules_and_the_next_write_sweeps_it_with_one_fact()
    {
        var gate = s.Policy(clock);
        var until = clock.Now.AddHours(1);
        await gate.SetAsync(Allow("assistant", Acts.Configure, Repo, until), s.Root, Ct);
        Assert.Equal(Effect.Allow, Configure(gate).Effect);
        clock.Now = until.AddSeconds(-1);
        Assert.Equal(Effect.Allow, Configure(gate).Effect);
        clock.Now = until;
        Assert.Equal(Effect.Ask, Configure(gate).Effect);
        Assert.DoesNotContain(gate.Standing().Rules, r => r.Until is not null);   // dead: never shown, never decided on
        Assert.Equal(0, Facts("rules", "rule.expired"));   // no timer sweeps it
        await gate.SetAsync(Allow("assistant", Acts.Configure, "machine/other"), s.Root, Ct);
        Assert.Equal(1, Facts("rules", "rule.expired"));
        await gate.SetAsync(Allow("assistant", Acts.Configure, "machine/more"), s.Root, Ct);
        Assert.Equal(1, Facts("rules", "rule.expired"));   // swept once
    }

    [Fact]
    public async Task An_always_has_no_end_and_stays_whatever_the_clock_says()
    {
        var gate = s.Policy(clock);
        await gate.SetAsync(Allow("assistant", Acts.Configure, Repo), s.Root, Ct);
        clock.Now = clock.Now.AddDays(400);
        Assert.Equal(Effect.Allow, Configure(gate).Effect);
    }

    [Fact]
    public async Task A_session_allow_decides_only_calls_of_its_open_session_for_a_held_act_and_a_command_and_when_the_session_closes_it_matches_nothing_and_leaves_the_standing_rules_and_the_next_write_sweeps_it_with_a_fact()
    {
        HashSet<string> open = ["s-1", "s-2"];
        var gate = new Gate(s.Path, clock, id => open.Contains(id));
        await gate.SetAsync(Allow("assistant", Acts.Configure, Repo, session: "s-1"), s.Root, Ct);
        await gate.SetAsync(Allow("assistant", Acts.Configure, Repo, session: "s-2"), s.Root, Ct);   // a rule of its own beside the first
        await gate.SetAsync(Allow("builder", Act.Run, "machine", session: "s-1", pattern: "ls *"), s.Root, Ct);
        Assert.Equal([Effect.Allow, Effect.Allow, Effect.Ask, Effect.Ask], [Configure(gate, "s-1").Effect, Configure(gate, "s-2").Effect, Configure(gate, "s-3").Effect, Configure(gate).Effect]);
        Decision Ran(string session) => gate.Decide(Act.Running("builder", Repo, "a", [["ls", "x"]], session));
        Assert.Equal([Effect.Allow, Effect.Ask], [Ran("s-1").Effect, Ran("s-2").Effect]);
        Assert.Contains("s-1", File.ReadAllText(Path.Combine(s.Path, "decided.jsonl")));   // the decision says whose session it was

        open.Remove("s-1");   // the reader says it closed: nothing was told to the gate
        Assert.Equal([Effect.Ask, Effect.Allow, Effect.Ask], [Configure(gate, "s-1").Effect, Configure(gate, "s-2").Effect, Ran("s-1").Effect]);
        Assert.Equal("s-2, 0", string.Join(", ", gate.Standing().Rules.Select(r => r.Session).OfType<string>().Append($"{Facts("rules", "rule.expired")}")));   // only the open session's rule stands, and no exit swept the other
        await gate.SetAsync(Allow("assistant", Acts.Configure, "machine/other"), s.Root, Ct);
        Assert.Equal(2, Facts("rules", "rule.expired"));   // the one write path sweeps both
    }

    [Fact]
    public async Task A_reader_that_cannot_say_whether_a_session_is_open_counts_that_sessions_rules_as_gone_and_every_other_decision_stands()
    {
        var gate = new Gate(s.Path, clock, _ => throw new IOException("the ledger cannot be read"));
        await gate.SetAsync(Allow("assistant", Acts.Configure, Repo), s.Root, Ct);
        await gate.SetAsync(Allow("assistant", Acts.Configure, "machine/other", session: "s-1"), s.Root, Ct);
        Assert.Equal([Effect.Allow, Effect.Allow, Effect.Ask], [Configure(gate).Effect, Configure(gate, "s-2").Effect, gate.Decide(Act.Of(Acts.Configure, "machine/other", "a", "assistant", session: "s-1")).Effect]);
    }

    [Fact]
    public async Task A_lifetime_on_an_ask_or_a_deny_is_refused_at_the_write()
    {
        var gate = s.Policy(clock);
        var until = clock.Now.AddHours(1);
        Assert.Equal(Refusal.Row, await Refused(gate.SetAsync(new("assistant", Acts.Configure, null, Repo, null, Effect.Deny, null, default, "", Until: until), s.Root, Ct)));
        Assert.Equal(Refusal.Row, await Refused(gate.SetAsync(new("builder", Act.Part, null, Repo, null, Effect.Ask, "supervisor", default, "", Session: "s-1"), s.Root, Ct)));
    }

    [Fact]
    public async Task A_call_a_dead_rule_covered_carries_when_it_ended_until_the_sweep_and_a_call_a_live_rule_decides_carries_nothing()
    {
        var gate = s.Policy(clock);
        var until = clock.Now.AddHours(1);
        await gate.SetAsync(Allow("assistant", Acts.Configure, Repo, until), s.Root, Ct);
        Assert.Null(Configure(gate).Ended);
        clock.Now = until.AddMinutes(5);
        Assert.Equal(until, Configure(gate).Ended);
        await gate.SetAsync(Allow("assistant", Acts.Configure, "machine/other"), s.Root, Ct);
        Assert.Null(Configure(gate).Ended);   // swept: the file has nothing to read it from
    }

    [Fact]
    public async Task A_candidate_allow_tried_against_a_call_names_the_stricter_rule_that_still_decides_and_allows_where_there_is_none()
    {
        var gate = s.Policy(clock);
        await gate.SetAsync(new("builder", Act.Run, "git *", "machine", null, Effect.Ask, "supervisor", default, ""), s.Root, Ct);
        IReadOnlyList<Rule> Candidates(params string[] patterns) => [.. patterns.Select(p => Allow("builder", Act.Run, Repo, pattern: p))];
        var git = Act.Running("builder", Repo, "a", [["git", "status"]]);
        var beneath = gate.With(git, Candidates("git status *"));
        Assert.Equal((Effect.Ask, "git *"), (beneath.Effect, beneath.Rule!.Pattern));   // the rule a card names
        var free = gate.With(Act.Running("builder", Repo, "a", [["ls", "x"]]), Candidates("ls *"));
        Assert.Equal(Effect.Allow, free.Effect);
        Assert.NotEqual(Effect.Allow, gate.Explain(Act.Running("builder", Repo, "a", [["ls", "x"]])).Effect);   // written nowhere
    }

    [Fact]
    public async Task A_non_root_writer_may_not_turn_a_timed_allow_into_an_always_nor_put_its_end_later_but_may_end_it_sooner()
    {
        var gate = s.Policy(clock);
        await gate.SetAsync(Allow("writer", Acts.Grant, "machine"), s.Root, Ct);
        var until = clock.Now.AddHours(1);
        await gate.SetAsync(Allow("helper", Act.Run, "machine", until, pattern: "ls *"), s.Root, Ct);
        var writer = Agent("writer");
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Allow("helper", Act.Run, "machine", pattern: "ls *"), writer, Ct)));   // an always
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Allow("helper", Act.Run, "machine", until.AddHours(1), pattern: "ls *"), writer, Ct)));   // later
        await gate.SetAsync(Allow("helper", Act.Run, "machine", until.AddMinutes(-30), pattern: "ls *"), writer, Ct);   // sooner
        Assert.Equal(until.AddMinutes(-30), gate.Standing().Rules.Single(r => r.Pattern == "ls *" && r.Role == "helper").Until);
    }

    [Fact]
    public async Task A_writer_whose_hold_is_timed_hands_on_only_within_its_end_and_a_hold_by_a_session_rule_hands_nothing_on_even_in_that_session()
    {
        var gate = s.Policy(clock);
        var until = clock.Now.AddHours(1);
        await gate.SetAsync(Allow("keeper", Acts.Grant, "machine"), s.Root, Ct);
        await gate.SetAsync(Allow("keeper", Act.Run, "machine/ws", until, pattern: "*"), s.Root, Ct);   // every command at the place, for an hour
        var keeper = Agent("keeper");
        Rule Hand(DateTimeOffset? end) => Allow("other", Act.Run, Repo, end, pattern: "ls *");
        await gate.SetAsync(Hand(until.AddMinutes(-30)), keeper, Ct);
        await gate.SetAsync(Hand(until), keeper, Ct);
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Hand(until.AddMinutes(1)), keeper, Ct)));
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Hand(null), keeper, Ct)));

        await gate.SetAsync(Allow("sitter", Acts.Grant, "machine"), s.Root, Ct);
        await gate.SetAsync(Allow("sitter", Act.Run, "machine/ws", session: "s-9", pattern: "*"), s.Root, Ct);
        var sitter = Agent("sitter", "s-9");
        await gate.SetAsync(Allow("sitter", Act.Run, "machine/ws", session: "s-9", pattern: "ls *"), s.Root, Ct);
        Assert.Equal(Effect.Allow, gate.Decide(Act.Running("sitter", Repo, "a", [["ls", "x"]], "s-9")).Effect);   // it holds in its session (a bare `*` matches no command: its rule is the hold, an `ls *` beside it the allow)
        Assert.Equal(Refusal.Wider, await Refused(gate.SetAsync(Allow("other", Act.Run, Repo, until, pattern: "cat *"), sitter, Ct)));   // and hands nothing on
    }

    [Fact]
    public async Task A_lifetime_rule_never_replaces_a_same_key_rule_that_is_not_one_of_the_same_kind_so_a_restriction_and_an_always_stand_and_a_candidate_beneath_a_same_key_ask_is_beneath()
    {
        var gate = s.Policy(clock);
        var ask = new Rule("builder", Act.Run, "npm publish *", Repo, null, Effect.Ask, "supervisor", default, "");
        await gate.SetAsync(ask, s.Root, Ct);
        await gate.SetAsync(Allow("builder", Act.Run, "machine", pattern: "npm *"), s.Root, Ct);   // the broader always
        var timed = Allow("builder", Act.Run, Repo, clock.Now.AddHours(1), pattern: "npm publish *");
        Assert.Equal(Refusal.Row, await Refused(gate.SetAsync(timed, s.Root, Ct)));   // never in place of the ask, even for root
        var publish = Act.Running("builder", Repo, "a", [["npm", "publish"]]);
        Assert.Equal("npm publish *", gate.With(publish, [timed]).Rule!.Pattern);   // the card is told it is beneath the ask
        clock.Now = clock.Now.AddHours(2);
        await gate.SetAsync(Allow("builder", Act.Run, "machine/other", pattern: "ls *"), s.Root, Ct);   // a write after the end: the sweep
        Assert.Equal((Effect.Ask, "supervisor"), (gate.Decide(publish).Effect, gate.Decide(publish).Resolver));   // the restriction stands
        Assert.Contains(gate.Standing().Rules, r => r.Effect == Effect.Ask && r.Pattern == "npm publish *");

        var always = Allow("builder", Act.Run, Repo, pattern: "make docs *");
        await gate.SetAsync(always, s.Root, Ct);
        var downgrade = always with { Until = clock.Now.AddHours(1) };
        await gate.SetAsync(downgrade, s.Root, Ct);   // over an equal always it changes nothing
        Assert.Null(gate.Standing().Rules.Single(r => r.Pattern == "make docs *").Until);
        Assert.Equal(Effect.Allow, gate.With(Act.Running("builder", Repo, "a", [["make", "docs"]]), [downgrade]).Effect);   // already allowed: nothing to add
    }
}
