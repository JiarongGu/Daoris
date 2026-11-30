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
}
