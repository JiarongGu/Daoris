using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

public class SessionPlaceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, string title, int minutes = 0, params string[] children) =>
        new(id, kind, 1, Text.Written(title), null, RowState.Working, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), "tier"), children);

    static Section Story(Layout panel) => panel.Regions.Single(r => r.Id == "region/main").Sections.Single(s => s.Id == "section/story");

    [Fact]
    public void A_lines_place_holds_its_run_as_one_card_row_among_its_story_in_time_order_and_no_other_lines_run()
    {
        // A run's title is the quest it delivers, and a line's id is its quest's; its requirements stand under it as its children, never beside it.
        var rows = new[]
        {
            Of("line/q1", "line", "Add b"), Of("line/q2", "line", "Add c"),
            Of("story/q1/000000", "story", "began", 1), Of("story/q1/000001", "story", "said", 5), Of("story/q2/000000", "story", "other", 2),
            Of("run-1", "run", "q1", 3, "run-1/checks", "run-1/reader"), Of("run-1/checks", "requirement", "checks", 3), Of("run-1/reader", "requirement", "reader", 3),
            Of("run-2", "run", "q2", 3, "run-2/checks"), Of("run-2/checks", "requirement", "checks", 3),
        };

        var panel = Places.Of("session/q1", rows, Noon, Places.Tail);

        Assert.Equal(["story/q1/000000", "run-1", "story/q1/000001"], Story(panel).Members);
        Assert.Empty(Story(Places.Of("session/q3", rows, Noon, Places.Tail)).Members);
    }

    [Fact]
    public void A_tail_cuts_the_story_to_its_newest_entries_and_says_how_many_are_not_shown_but_keeps_the_run()
    {
        var rows = new[]
        {
            Of("story/q1/000000", "story", "a", 1), Of("story/q1/000001", "story", "b", 2), Of("story/q1/000002", "story", "c", 4),
            Of("run-1", "run", "q1", 0),
        };

        var story = Story(Places.Of("session/q1", rows, Noon, 2));

        Assert.Equal(["run-1", "story/q1/000001", "story/q1/000002"], story.Members);
        Assert.Equal("1", story.Detail!.Words!.Args!["count"]);
    }
}
