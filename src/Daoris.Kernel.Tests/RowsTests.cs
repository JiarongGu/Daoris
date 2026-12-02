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

        Assert.Equal(Shape.Line, plain.Shape);
        Assert.Equal(Shape.Card, (plain with { Shape = Shape.Card }).Shape);
        Assert.Contains("Region", Enum.GetNames<Shape>());   // the closed set holds the structural rows Views makes as well
    }

    [Fact]
    public void A_part_of_words_carries_parts_one_level_down_as_an_actor_carries_its_role_and_no_further()
    {
        var role = new Words("role.build");
        var said = new Words("k", null, new Dictionary<string, Words> { ["by"] = new Words("actor.agent", null, new Dictionary<string, Words> { ["role"] = role }) });

        Assert.Throws<ArgumentException>(() => new Words("k", null, new Dictionary<string, Words> { ["by"] = said }));
        Assert.Same(role, said.Parts!["by"].Parts!["role"]);
    }
}
