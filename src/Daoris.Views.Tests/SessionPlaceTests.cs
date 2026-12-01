using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

public class SessionPlaceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, string title, params string[] children) =>
        new(id, kind, 1, Text.Written(title), null, RowState.Working, null, Noon, null, [], new Evidence("read", Noon, "tier"), children);

    [Fact]
    public void A_lines_panel_shows_the_delivery_run_of_that_line_with_its_requirements_and_no_other_runs()
    {
        // A run's title is the quest it delivers, and a line's id is its quest's.
        var rows = new[]
        {
            Of("line/q1", "line", "Add b"), Of("line/q2", "line", "Add c"),
            Of("run-1", "run", "q1", "run-1/checks", "run-1/reader"), Of("run-1/checks", "requirement", "checks"), Of("run-1/reader", "requirement", "reader"),
            Of("run-2", "run", "q2", "run-2/checks"), Of("run-2/checks", "requirement", "checks"),
        };

        var panel = Places.Of("session/q1", rows, Noon, Places.Tail);

        Assert.Equal(["run-1"], panel.Sections.Single(s => s.Id == "section/run").Members);   // its requirements stand under it, as its children
        Assert.Empty(Places.Of("session/q3", rows, Noon, Places.Tail).Sections.Single(s => s.Id == "section/run").Members);
    }
}
