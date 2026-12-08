using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Kernel.Tests;

public class RowsTests
{
    static readonly Words Some = new("key");

    [Fact]
    public void A_text_and_an_answer_hold_exactly_one_of_their_two_fields()
    {
        Assert.Throws<ArgumentException>(() => new Text(null, null));
        Assert.Throws<ArgumentException>(() => new Text(Some, "both"));
        Assert.Throws<ArgumentException>(() => new Answer(null, null));
        Assert.Throws<ArgumentException>(() => new Answer(new Row("a", "k", 1, Text.Written("t"), null, RowState.Idle, null, null, null, [],
            new Evidence("said", default, null), []), Some));
        Assert.Equal("t", Text.Written("t").Authored);
        Assert.Equal("key", new Answer(null, Some).Refusal!.Key);
    }

    [Fact]
    public void A_row_carries_its_shape_which_is_a_line_unless_its_source_says_otherwise()
    {
        var plain = new Row("a", "k", 1, Text.Written("t"), null, RowState.Idle, null, null, null, [], new Evidence("said", default, null), []);

        Assert.Equal(Shape.Inline, plain.Shape);
        Assert.Equal(Shape.Card, (plain with { Shape = Shape.Card }).Shape);
        Assert.Contains("Region", Enum.GetNames<Shape>());   // the closed set holds the structural rows Views makes as well
    }

    [Fact]
    public void A_part_of_words_carries_parts_one_level_down_as_an_actor_carries_its_role_and_no_further()
    {
        var role = new Words("role.builder");
        var said = new Words("k", null, new Dictionary<string, Words> { ["by"] = new Words("actor.agent", null, new Dictionary<string, Words> { ["role"] = role }) });

        Assert.Throws<ArgumentException>(() => new Words("k", null, new Dictionary<string, Words> { ["by"] = said }));
        Assert.Same(role, said.Parts!["by"].Parts!["role"]);
    }

    [Fact]
    public async Task A_feed_sends_a_changed_row_once_at_a_higher_version_nothing_for_a_refresh_that_changed_nothing_and_a_row_gone_as_removed()
    {
        static Row Titled(string id, string title) => new(id, "k", 0, Text.Written(title), null, RowState.Idle, null, null, null, [], new Evidence("read", default, null), []);
        IReadOnlyList<Row> built = [Titled("a", "first"), Titled("b", "kept")];
        var feed = new RowFeed(100, () => built);
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var watch = feed.Watch(bound.Token).GetAsyncEnumerator(bound.Token);
        async Task<RowChange> Next() => await watch.MoveNextAsync() ? watch.Current : throw new InvalidOperationException("the feed ended");

        var snapshot = new[] { await Next(), await Next() }.Cast<Upserted>().ToDictionary(u => u.Row.Id, u => u.Row.Version);   // a first sight starts at the start given
        Assert.Equal(new Dictionary<string, long> { ["a"] = 100, ["b"] = 100 }, snapshot);
        Assert.IsType<Settled>(await Next());   // the snapshot is whole

        built = [Titled("a", "second"), Titled("b", "kept")];
        feed.Refresh();
        feed.Refresh();   // nothing changed since: nothing is sent
        built = [Titled("a", "second")];
        feed.Refresh();

        var changed = Assert.IsType<Upserted>(await Next());
        Assert.Equal(("a", 101L, "second"), (changed.Row.Id, changed.Row.Version, changed.Row.Title.Authored));
        Assert.Equal(new Removed("b", 101), await Next());   // the next is the removal: a was sent once
    }

    [Fact]
    public void A_row_whose_compared_content_binds_a_digest_it_does_not_show_moves_its_version_with_that_digest_alone()
    {
        var row = new Row("apply", "k", 0, Text.Written("Apply"), null, RowState.Idle, null, null, null, [], new Evidence("read", default, null), []);
        var digest = "one";
        var feed = new RowFeed(100);
        string Bound(Row r) => RowFeed.Content(r) + digest;

        feed.Apply([row], Bound);
        feed.Apply([row], Bound);   // nothing moved: nothing is sent
        Assert.Equal(100, feed.Find("apply")!.Version);
        digest = "two";
        feed.Apply([row], Bound);   // the same row as shown, a new plan behind it

        Assert.Equal(101, feed.Find("apply")!.Version);
    }
}
