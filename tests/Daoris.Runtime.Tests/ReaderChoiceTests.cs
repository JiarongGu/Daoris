using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class ReaderChoiceTests
{
    // Ready casts as "name:family" in cast order; avoided makers in order, "?" for a session whose maker is unknown.
    [Theory]
    [InlineData("a:A b:B", "A", "b", false)]
    [InlineData("a:A b:B c:C", "A B", "c", false)]
    [InlineData("a:A b:B", "A B", "b", true)]
    [InlineData("b:B a:A", "A B", "b", true)]
    [InlineData("a:A x:A", "A", "a", true)]
    [InlineData("a:A", "A A", "a", true)]
    [InlineData("b:B", "? A", "b", true)]
    [InlineData("b:B", "", "b", false)]
    [InlineData("", "A", null, false)]
    public async Task A_reader_avoids_the_makers_in_order_and_is_a_fall_back_on_one_or_beside_an_unknown_one(
        string ready, string makers, string? chosen, bool fallback)
    {
        var casts = ready.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => (c.Split(':')[0], c.Split(':')[1]));
        var avoid = makers.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => m == "?" ? null : m).ToList();
        var pick = await RuntimeService.PickAsync(casts.ToAsyncEnumerable(), avoid);
        Assert.Equal(chosen, pick?.Choice);
        Assert.Equal(fallback, pick is { } p && RuntimeService.FallsBack(avoid, p.Family));
    }
}
