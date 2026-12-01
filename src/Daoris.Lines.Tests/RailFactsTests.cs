using Daoris.Agents;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>What a line states of where it runs, for the session rail: its repository, the access its builder has, and where it landed.</summary>
public class RailFactsTests
{
    [Fact]
    public void A_line_states_its_repository_the_access_its_builder_runs_with_and_where_it_landed_each_about_the_line()
    {
        var started = new Started("q", "r", "run", "q", "T", "B", "A", "base", "c", "p", "stub");
        LineState Of(params LineFact[] facts) => LineState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (LineFact)started)));
        var open = new PartOpened(1, "stub", "a", "a-id", "conv", "start", null, "full");

        var facts = LineRows.Describe("q", Of(open, new LandedOn("tip", "main", "cand"))).Where(r => r.Kind == "fact").ToDictionary(r => r.Class!);
        var before = LineRows.Describe("q", Of()).Where(r => r.Kind == "fact").Select(r => r.Class).ToList();

        Assert.All(facts.Values, f => Assert.Equal("q", f.Subject));
        Assert.Equal("r", facts["repo"].Detail!.Authored);
        Assert.Equal("lines.access.full", facts["access"].Detail!.Words!.Key);
        Assert.Equal("main", facts["landed"].Detail!.Authored);
        Assert.Equal(["repo"], before);   // no part has opened and nothing has landed: only what is known is stated
    }

    [Fact]
    public void A_part_states_its_context_its_tokens_summed_over_its_turns_by_model_the_servers_given_with_their_calls_and_when_it_is_in_a_tool()
    {
        var started = new Started("q", "r", "run", "q", "T", "B", "A", "base", "c", "p", "stub");
        LineState Of(params LineFact[] facts) => LineState.Of(facts.Select(f => (DateTimeOffset.UnixEpoch, f)).Prepend((DateTimeOffset.UnixEpoch, (LineFact)started)));
        var (open, at) = (new PartOpened(1, "stub", "a", "a-id", "conv", "start", "actor-1", "full"), DateTimeOffset.UnixEpoch);
        var calling = new RunFact[] { new ServerGiven(at, "daoris", false), new ContextNow(at, 250, 1000), new ToolCalled(at, "c1", "daoris", "ask", CallState.Open), new ToolCalled(at, "c2", "clock", "t", CallState.Done) }
            .Aggregate(new PartFigures { Brief = 400, Tools = 40 }, (f, fact) => f.Take(fact));
        Dictionary<string, Row> Rows(LineState state, PartFigures figures) =>
            LineRows.Describe("q", state, null, new Dictionary<int, PartFigures> { [1] = figures }, _ => new Words("actor.agent")).ToDictionary(r => r.Id);

        var during = Rows(Of(open), calling);
        Assert.Equal(("lines.part.tool", "actor.agent"), (during["part/q/1"].WaitsOn!.Words!.Key, during["part/q/1"].Detail!.Words!.Parts!["actor"].Key));
        Assert.Equal((25, "lines.context.share"), (during["context/q/1"].Figures!["share"], during["context/q/1"].Detail!.Words!.Key));
        Assert.Equal(["context/q/1/brief", "context/q/1/tools", "context/q/1/own"], during["context/q/1"].Children);   // Daoris's own estimates, then the agent's own
        Assert.Equal(("lines.server.given", 0), (during["server/q/1/daoris"].Detail!.Words!.Key, during["server/q/1/daoris"].Figures!["calls"]));
        Assert.DoesNotContain("server/q/1/clock", during.Keys);   // a server Daoris did not give is the agent's own

        var turn = new TurnEnded(1, "x", new Tokens(10, 20, 3), new Dictionary<string, Tokens> { ["m"] = new(10, 20, 3) });
        var after = Rows(Of(open, turn, turn), calling.Take(new ToolCalled(at, "c1", "daoris", "ask", CallState.Done)));
        Assert.Equal("lines.part.idle", after["part/q/1"].WaitsOn!.Words!.Key);
        Assert.Equal((RowState.Done, "lines.server.answered", 1), (after["server/q/1/daoris"].State, after["server/q/1/daoris"].Detail!.Words!.Key, after["server/q/1/daoris"].Figures!["calls"]));
        Assert.Equal(new Dictionary<string, int> { ["input"] = 20, ["cached"] = 40, ["output"] = 6 }, after["usage/q/1"].Figures);
        Assert.Equal(("usage/q/1/m", 40), (Assert.Single(after["usage/q/1"].Children), after["usage/q/1/m"].Figures!["cached"]));
        Assert.Equal(["a-id"], after["fact/q/account/a-id"].Children);   // the account the part ran on, whose windows the usage card shows

        var none = Rows(Of(open), new PartFigures());
        Assert.Equal(("lines.not-reported", "lines.not-reported"), (none["context/q/1"].Detail!.Words!.Key, none["usage/q/1"].Detail!.Words!.Key));
    }
}
