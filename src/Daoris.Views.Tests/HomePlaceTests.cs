using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

public class HomePlaceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, RowState state, int minutes, params string[] children) =>
        new(id, "x", 1, Text.Written(id), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), children);

    [Fact]
    public void Each_row_stands_in_the_section_its_state_names_and_a_child_stands_only_under_its_parent()
    {
        var rows = new[]
        {
            Of("late", RowState.NeedsYou, 5), Of("early", RowState.NeedsYou, 1), Of("run", RowState.Working, 2), Of("wait", RowState.Waiting, 3),
            Of("old", RowState.Done, -60), Of("new", RowState.Done, 4), Of("bad", RowState.Failed, 6), Of("idle", RowState.Idle, 1),
            Of("parent", RowState.Working, 0, "kid"), Of("kid", RowState.NeedsYou, 0),
        };

        var sections = HomePlace.Sections(rows, Noon);

        Assert.Equal(["early", "late"], sections[HomePlace.Waiting]);   // the oldest first; the child is under its parent
        Assert.Equal(["parent", "run", "wait"], sections[HomePlace.Moving]);
        Assert.Equal(["bad", "new"], sections[HomePlace.Finished]);   // the newest first; the one that ended before the owner left is not news
    }
}
