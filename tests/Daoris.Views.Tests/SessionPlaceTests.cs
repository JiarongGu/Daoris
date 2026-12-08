using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

public class SessionPlaceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, string title, int minutes = 0, string? subject = null, params string[] children) =>
        new(id, kind, 1, Text.Written(title), null, RowState.Working, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), "tier"), children, Shape.Inline, subject);

    static Section Story(Layout panel) => panel.Regions.Single(r => r.Id == "region/main").Sections.Single(s => s.Id == "section/story");

    [Fact]
    public void A_sessions_place_holds_its_run_as_one_card_row_where_it_began_among_its_story_and_no_other_sessions_run()
    {
        // A landing names its session by Subject, never by its words: a landing titled anything joins the session its Subject is. Its requirements stand under it as its children.
        var rows = new[]
        {
            Of("line/q1", "line", "Add b", subject: "q1"), Of("line/q2", "line", "Add c", subject: "q2"),
            Of("story/q1/000000", "story", "began", 1), Of("story/q1/000001", "story", "submitted", 2), Of("story/q1/000002", "story", "said", 5), Of("story/q2/000000", "story", "other", 2),
            Of("landing-1", "landing", "Delivery landing, reworded", 3, "q1", "landing-1/checks", "landing-1/reader"), Of("landing-1/checks", "requirement", "checks", 3), Of("landing-1/reader", "requirement", "reader", 3),
            Of("landing-2", "landing", "q1", 3, "q2", "landing-2/checks"), Of("landing-2/checks", "requirement", "checks", 3),
        };

        var panel = Places.Of("session/q1", rows, Noon, Places.Tail);

        Assert.Equal(["story/q1/000000", "story/q1/000001", "landing-1", "story/q1/000002"], Story(panel).Members);
        Assert.Empty(Story(Places.Of("session/q3", rows, Noon, Places.Tail)).Members);
    }

    [Fact]
    public void A_tail_cuts_the_story_to_its_newest_entries_and_says_how_many_are_not_shown_but_keeps_the_run()
    {
        var rows = new[]
        {
            Of("story/q1/000000", "story", "a", 1), Of("story/q1/000001", "story", "b", 2), Of("story/q1/000002", "story", "c", 4),
            Of("landing-1", "landing", "t", 0, "q1"),
        };

        var story = Story(Places.Of("session/q1", rows, Noon, 2));

        Assert.Equal(["landing-1", "story/q1/000001", "story/q1/000002"], story.Members);
        Assert.Equal("1", story.Detail!.Words!.Args!["count"]);
    }

    [Fact]
    public void An_ask_stands_once_in_the_story_where_it_was_asked_its_requests_under_it_once_it_ended_and_each_request_on_its_own_while_its_question_waits()
    {
        var rows = new[]
        {
            Of("story/q1/000000", "story", "began", 1), Of("question/n-1", "question", "asked", 2, "q1", "request/rq-1") with { Shape = Shape.Fold, State = RowState.Done },
            Of("request/rq-1", "request", "answered", 3, "q1") with { State = RowState.Done }, Of("question/n-2", "question", "asking", 4, "q1", "request/rq-2", "request/rq-3") with { Shape = Shape.Fold, State = RowState.Waiting },
            Of("request/rq-2", "request", "timed out", 4, "q1") with { State = RowState.Failed }, Of("request/rq-3", "request", "open", 5, "q1") with { State = RowState.Waiting },
            Of("request/rq-9", "request", "another line", 2, "q2") with { State = RowState.Failed },
        };

        Assert.Equal(["story/q1/000000", "question/n-1", "request/rq-2", "request/rq-3"], Story(Places.Of("session/q1", rows, Noon, Places.Tail)).Members);
    }
}