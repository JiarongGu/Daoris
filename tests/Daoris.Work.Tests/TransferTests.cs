using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

public sealed partial class BoardTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Transfer_keeps_the_room_and_the_return_route_even_if_the_first_replacement_fails(bool stopping)
    {
        await Talking();
        await using var talk = await Talker(Events);
        var id = Id((await Ask("split", new { children = Delegations[..1] }, from: talk)).EnumerateArray().Single());
        await Delegate("d1");
        if (stopping) await Ask("stop", new { task = id }, from: talk);
        await Ask("reassign", new { task = id, role = "guide", companion = "c-2" }, seat: "desktop");
        await LetGo("d1");
        await Begin(await Take(runtime, Start), "d2", room: "d1");
        if (!stopping)
        {
            await Fact(new SessionFact.Closed("d2", null, "the driver could not sign in"));
            await Unheld(id, "ready");
            await Ask("reassign", new { task = id, companion = "c-3" }, seat: "desktop");
            await Begin(await Take(runtime, Start), "d3", room: "d1");
        }
        await PartBack(stopping ? "d2" : "d3", "17:45 集合。", room: "d1");
        Assert.Contains("17:45 集合。", (await Home()).Body);
        Assert.Equal(1, Said());
    }

    [Fact]
    public async Task Transfer_does_not_change_who_is_learning_before_the_old_session_stops()
    {
        await StartRecords();
        var task = await Written("lake", "c-1", "w1");
        await using var worker = await Lead("w1");
        await Ask("reassign", new { task, role = "guide", companion = "c-2" }, seat: "desktop");
        foreach (var audience in new[] { "companion", "role" })
        {
            var lesson = await Ask("learn", new { task, audience, text = "先把名单读一遍。", why = "避免重名。" }, from: worker);
            Assert.Equal(audience == "role" ? "writer" : "c-1", lesson.GetProperty(audience).GetString());
        }
        await LetGo("w1");
        Assert.Empty(Lessons(await Take(runtime, Start)));
    }
}
