using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>A session pinned and caught up: what waits on root stands above the composer until settled, the digest stands at the read mark, and the rail lists the agents.</summary>
public class PinnedPlaceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Of(string id, string kind, int minutes, RowState state = RowState.Idle, Shape shape = Shape.Line, string? subject = null, string? @class = null, params string[] children) =>
        new(id, kind, 1, Text.Written(id), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon.AddMinutes(minutes), null), children, shape, subject, null, null, @class);

    static Row Line(params string[] parts) => Of("line/q1", "line", 0, RowState.Working, subject: "q1", children: parts);

    static Region Region(Layout layout, string id) => layout.Regions.Single(r => r.Id == id);

    [Fact]
    public void An_open_wait_of_the_line_is_pinned_above_the_composer_oldest_first_and_once_settled_stands_in_the_story_where_it_arose()
    {
        var rows = new[]
        {
            Line(), Of("story/q1/000000", "story", 1), Of("story/q1/000001", "story", 9),
            Of("question/b", "question", 6, RowState.NeedsYou, Shape.Card, "q1"), Of("question/a", "question", 3, RowState.NeedsYou, Shape.Card, "q1"),
            Of("question/c", "question", 5, RowState.Done, Shape.Card, "q1"), Of("question/other", "question", 2, RowState.NeedsYou, Shape.Card, "q2"),
        };

        var layout = Places.Of("session/q1", rows, Noon, Places.Tail);

        Assert.Equal(["question/a", "question/b"], Region(layout, "region/composer").Sections.Single(s => s.Id == "section/waits").Members);
        Assert.Equal(["story/q1/000000", "question/c", "story/q1/000001"], Region(layout, "region/main").Sections.Single(s => s.Id == "section/story").Members);
    }

    [Fact]
    public void The_digest_stands_at_the_read_mark_and_counts_what_happened_since_by_class_each_line_jumping_to_the_first_of_its_kind()
    {
        var rows = new[]
        {
            Line(), Of("story/q1/000000", "story", 1, @class: "turn"), Of("story/q1/000001", "story", 2, @class: "told"),
            Of("story/q1/000002", "story", 11, @class: "turn"), Of("story/q1/000003", "story", 12, @class: "turn"), Of("story/q1/000004", "story", 13, @class: "failure"),
        };

        var layout = Places.Of("session/q1", rows, Noon.AddMinutes(10), Places.Tail);

        Assert.Equal(["story/q1/000000", "story/q1/000001", "digest/q1", "story/q1/000002", "story/q1/000003", "story/q1/000004"],
            Region(layout, "region/main").Sections.Single(s => s.Id == "section/story").Members);
        var digest = layout.Extra.Single(r => r.Id == "digest/q1");
        Assert.Equal(Shape.Digest, digest.Shape);
        var lines = digest.Children.Select(c => layout.Extra.Single(r => r.Id == c)).ToList();
        Assert.Equal([("story/q1/000002", "2"), ("story/q1/000004", "1")], lines.Select(l => (l.Children.Single(), l.Title.Words!.Args!["count"])));
        Assert.All(lines, l => Assert.Equal("q1", l.Subject));   // a digest line is about the line; the entry it jumps to is what it names
        Assert.DoesNotContain(Places.Of("session/q1", rows, DateTimeOffset.MinValue, Places.Tail).Extra, r => r.Kind == "digest");   // never left: no read mark, no digest
    }

    [Fact]
    public void A_note_after_the_read_mark_is_counted_in_words_the_catalogues_hold()
    {
        var rows = new[] { Line(), Of("story/q1/000000", "story", 1, @class: "turn"), Of("story/q1/000001", "story", 11, @class: "note landed") };

        var digest = Places.Of("session/q1", rows, Noon.AddMinutes(10), Places.Tail).Extra.Single(r => r.Id == "digest/q1/note");

        var words = Lexicon.Of([typeof(ViewService).Assembly]);
        Assert.All(new[] { "en", "zh-Hans" }, language => Assert.DoesNotContain("views.digest", words.Say(digest.Title, language)));   // a key the catalogue lacks is shown as itself
    }

    [Fact]
    public void The_panel_beside_the_session_holds_the_agents_pane_with_the_parts_of_the_line()
    {
        var rows = new[] { Line("part/q1/1", "part/q1/2"), Of("part/q1/1", "part", 1, RowState.Done), Of("part/q1/2", "part", 2, RowState.Working) };

        var layout = Places.Of("session/q1", rows, Noon, Places.Tail);

        var rail = Region(layout, "region/rail");
        Assert.Equal(["part/q1/1", "part/q1/2"], rail.Sections.Single(s => s.Id == "pane/agents").Members);
        Assert.Equal(Shape.Agent, rail.Sections.Single(s => s.Id == "pane/agents").Draw);
    }
}
