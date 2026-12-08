using Daoris.Drivers;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>What a session states of where it runs, for the session rail: its repository, the access its builder has, and where it landed.</summary>
public class RailFactsTests
{
    [Fact]
    public void A_session_states_its_repository_the_access_its_builder_runs_with_and_where_it_landed_each_about_the_session()
    {
        var started = new Started("r", "base", "c", "p", "stub", "main");
        SessionState Of(params SessionFact[] facts) => SessionState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (SessionFact)started)));
        var open = new PartOpened(1, "stub", "a", "a-id", "conv", "start", null, "full", "bypassPermissions");

        var facts = SessionRows.Describe("q", "T", Of(open, new LandedOn("tip", "main", "cand"))).Where(r => r.Kind == "fact").ToDictionary(r => r.Class!);
        var before = SessionRows.Describe("q", "T", Of()).Where(r => r.Kind == "fact").Select(r => r.Class).ToList();

        Assert.All(facts.Values, f => Assert.Equal("q", f.Subject));
        Assert.Equal("r", facts["repo"].Detail!.Authored);
        // The mode that ran, in words; the agent's own id for it, as reported, only in the row under it
        Assert.Equal(("lines.access.full", null, "bypassPermissions"), (facts["access"].Detail!.Words!.Key, facts["access"].Detail!.Words!.Args, facts.Values.Single(f => f.Id == facts["access"].Children.Single()).Title.Authored));
        Assert.Equal("lines.access.asks-allowed", SessionRows.Describe("q", "T", Of(open with { Access = "asks", Mode = "default", PreAllowed = true })).Single(r => r.Class == "access").Detail!.Words!.Key);
        Assert.Equal(("lines.access.review", "agent"), SessionRows.Describe("q", "T", Of(open, new PartMode(1, "review", "agent", false))) is var later ? (later.Single(r => r.Class == "access").Detail!.Words!.Key, later.Single(r => r.Id == "fact/q/access/said").Title.Authored) : default);   // the mode it reported later; Codex's own
        Assert.Equal("main", facts["landed"].Detail!.Authored);
        Assert.Equal(["repo"], before);   // no part has opened and nothing has landed: only what is known is stated
        var work = new LandedFiles("abc1234def", "add b", [new LandedChange("b.txt", 1, 0, false)]);
        Assert.DoesNotContain(SessionRows.Describe("q", "T", Of(open, new LandedOn("tip", "main", "cand"), work)), r => r.Kind == "change");   // its copy still states them: never twice
        Assert.Equal(["landed/q/commit", "landed/q/file/b.txt"], SessionRows.Describe("q", "T", Of(open, new LandedOn("tip", "main", "cand"), work, new Tidied())).Where(r => r.Kind == "change").Select(r => r.Id));
    }

    [Fact]
    public void A_part_states_its_context_its_tokens_summed_over_its_turns_by_model_the_servers_given_with_their_calls_and_when_it_is_in_a_tool()
    {
        var started = new Started("r", "base", "c", "p", "stub", "main");
        SessionState Of(params SessionFact[] facts) => SessionState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (SessionFact)started)));
        var (open, at) = (new PartOpened(1, "stub", "a", "a-id", "conv", "start", "actor-1", "full"), DateTimeOffset.UnixEpoch);
        var calling = new RunFact[] { new ServerGiven(at, "daoris", false), new ServerGiven(at, "daoris", true), new ServerGiven(at, "files", false), new ContextNow(at, 250, 1000), new ToolCalled(at, "c1", "daoris", "ask", CallState.Open), new ToolCalled(at, "c2", "clock", "t", CallState.Done) }
            .Aggregate(new PartFigures().Sent("brief", 0) with { Tools = 40 }, (f, fact) => f.Take(fact));
        Dictionary<string, Row> Rows(SessionState state, PartFigures figures, int part = 1) =>
            SessionRows.Describe("q", "T", state, null, new Dictionary<int, PartFigures> { [part] = figures }, _ => new Words("actor.agent")).ToDictionary(r => r.Id);

        var during = Rows(Of(open), calling);
        Assert.Equal(("lines.part.tool", "actor.agent", "lines.tier.untold", "r"), (during["part/q/1"].WaitsOn!.Words!.Key, during["part/q/1"].Detail!.Words!.Parts!["actor"].Key, during["part/q/1"].Detail!.Words!.Parts!["tier"].Key, during["line/q"].Detail!.Authored));   // a tier not reported is said so; a session is named by its repository, never its id
        Assert.Equal((25L, "lines.context.share", "1"), (during["context/q/1"].Figures!["share"], during["context/q/1"].Detail!.Words!.Key, during["context/q/1"].Title.Words!.Args!["part"]));   // named by its part
        Assert.Equal(["context/q/1/brief", "context/q/1/tools", "context/q/1/own"], during["context/q/1"].Children);   // Daoris's own estimates, then the agent's own
        Assert.Equal(["output/q/1", "context/q/1", "mcp/q/1", "usage/q/1"], during["part/q/1"].Children);   // a start opens on what it said and what its agent reports
        Assert.Equal(["server/q/1/daoris", "server/q/1/files"], during["mcp/q/1"].Children);   // a server Daoris did not give is the agent's own
        Assert.Equal(("lines.server.connected", 0L), (during["server/q/1/daoris"].Detail!.Words!.Key, during["server/q/1/daoris"].Figures!["calls"]));
        Assert.False(calling.Take(new Daoris.Drivers.TurnEnded(at)).InTool);   // a turn's end closes the calls it left open

        // Calls count by call id; Daoris's own server is never red for a tool's own error, a server given is failed once every call through it failed.
        var ended = new RunFact[] { new ToolCalled(at, "c1", "daoris", "ask", CallState.Failed), new ToolCalled(at, "c1", "daoris", "ask", CallState.Failed), new ToolCalled(at, "c3", "files", "x", CallState.Failed) };
        var turn = new TurnEnded(1, "x", new Spent(3_000_000_000, 20, 3, new Dictionary<string, Spent> { ["m"] = new(10, 20, 3) }));
        var after = Rows(Of(open, turn, turn, new PartEnded(1, "Done", null, new Spent(1, 1, 1))), ended.Aggregate(calling, (f, fact) => f.Take(fact)));
        Assert.Equal((RowState.Done, "lines.server.answered", 1L), (after["server/q/1/daoris"].State, after["server/q/1/daoris"].Detail!.Words!.Key, after["server/q/1/daoris"].Figures!["calls"]));
        Assert.Equal(RowState.Failed, after["server/q/1/files"].State);
        Assert.Equal(new Dictionary<string, long> { ["input"] = 6_000_000_001, ["cached"] = 41, ["output"] = 7 }, after["usage/q/1"].Figures);   // a part's end says what its last turn spent, too
        Assert.Equal(("usage/q/1/m", 40L), (Assert.Single(after["usage/q/1"].Children), after["usage/q/1/m"].Figures!["cached"]));
        Assert.Equal(["a-id"], after["fact/q/account/a-id"].Children);   // the account the part ran on, whose windows the usage card shows

        var none = Rows(Of(open), new PartFigures());
        Assert.Equal(("lines.not-reported", "lines.not-reported"), (none["context/q/1"].Detail!.Words!.Key, none["usage/q/1"].Detail!.Words!.Key));
        var restarted = Rows(Of(open, turn, new PartOpened(2, "stub", "a", "a-id", "conv", "restart")), new PartFigures(), part: 2);   // part 1 opened before this host began
        Assert.Equal(("lines.not-kept", "lines.not-kept", "lines.tokens"), (restarted["context/q/1"].Detail!.Words!.Key, restarted["mcp/q/1"].Detail!.Words!.Key, restarted["usage/q/1"].Detail!.Words!.Key));
    }
}
