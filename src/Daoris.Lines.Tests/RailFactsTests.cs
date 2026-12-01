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
}
