using Xunit;

namespace Daoris.Host.Tests;

public sealed class HandingOutTests : HostFixture
{
    // The window cannot know what a new project still needs, so Work's reason comes with the refusal (#6443).
    [Fact]
    public async Task A_part_that_cannot_be_placed_tells_the_person_why()
    {
        var window = await Interactive();
        var row = "task/" + (await Press(window, "home", "open", Draft)).TaskId;
        var refusal = (await Press(window, row, "split", new { children = new[] { new { title = "Page", brief = "write it", role = "writer", repository = "notes" } } })).Refusal!;
        Assert.Equal("views.denied", refusal.Words.Key);
        Assert.StartsWith("notes is not a registered repository.", refusal.Text);
    }
}
