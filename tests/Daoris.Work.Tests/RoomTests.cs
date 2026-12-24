using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// A room is a named part of a workspace that work can be opened in, sent to and come back to. The workspace and the name together say which one.
public sealed partial class BoardTests
{
    static (string?, string?) At(Message start) => ((start.Attrs["workspace"] as Value.Text)?.V, (start.Attrs["room"] as Value.Text)?.V);

    async Task<(string? Workspace, string? Room)> PlaceOf(string task)
    {
        var shown = await Ask("status", new { task });
        string? Given(string key) => shown.TryGetProperty(key, out var value) ? value.GetString() : null;
        Assert.Equal("", shown.GetProperty("repository").GetString());
        return (Given("workspace"), Given("room"));
    }

    [Fact]
    public async Task A_later_request_in_a_room_goes_on_from_what_the_room_has_and_a_room_of_the_same_name_elsewhere_knows_nothing_of_it()
    {
        await StartRecords();
        var card = new KeptFile("水鸟卡.docx", "results/w1/7/水鸟卡.docx", 5);
        async Task<(string Task, Message Start)> Enter(string workspace, string session, string named = "水鸟")
        {
            var task = Id(await Ask("open", new { title = "观察卡", brief = Words, workspace, room = named }, seat: "desktop"));
            var start = await Room(session);
            await Begin(start, session, room: session);
            return (task, start.Message.Message);
        }

        var (first, started) = await Enter("花园", "w1");
        Assert.Equal(("花园", "水鸟"), At(started));
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Notice) { Files = [card] }.ToMessage());
        var read = await Room("r1", reader: true);
        Assert.Equal(("花园", "水鸟"), At(read.Message.Message));
        await Begin(read, "r1", reader: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack("w1");
        await Settles(first, "done");

        Assert.DoesNotContain(Notice, (await Enter("湖区", "w2")).Start.Body);

        var (third, again) = await Enter("花园", "w3");
        Assert.Contains(Notice, again.Body);
        Assert.Contains(card.Place, again.Body);
        Assert.Equal([card.Path], Going(again));
        // Whoever judges the new result judges it by its own request.
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w3", "第二版。").ToMessage());
        Assert.DoesNotContain(Notice, (await Room("r3", reader: true)).Message.Message.Body);
        // What is still under way there is named beside what is done, and each room is named to whoever works in another.
        var (fourth, beside) = await Enter("花园", "w4");
        Assert.Contains(Notice, beside.Body);
        Assert.Contains($"- Task {third} (观察卡): checking.", beside.Body);
        var elsewhere = (await Enter("花园", "w5", "土壤")).Start.Body;
        Assert.DoesNotContain(Notice, elsewhere);
        Assert.Contains("- 水鸟", elsewhere);

        string[] Tasks(JsonElement page) => [.. page.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("task").GetString()!).Distinct().Order()];
        Assert.Equal([first, third, fourth], Tasks(await Ask("record", new { workspace = "花园", room = "水鸟" })));
        Assert.Empty(Tasks(await Ask("record", new { workspace = "湖区", room = "土壤" })));
    }

    [Fact]
    public async Task A_part_goes_to_the_room_it_names_stays_in_the_one_it_came_from_and_is_told_apart_by_workspace_and_name()
    {
        const string Question = "雨天怎么走？";
        var task = await Leading(workspace: "camp");
        await using var lead = await Lead("lead", Events, Target("valley", "events"));
        static object Part(string? room, string? workspace = null, string role = "events", string? repository = null, string brief = Question) =>
            Named(new { title = "路线", brief, role, workspace, room, repository });
        async Task<string[]> Handed(Handle from, params object[] children) => [.. (await Ask("split", new { children }, from: from)).EnumerateArray().Select(Id)];
        async Task<string> Refused(object part) => (await Ask("split", new { task, children = new[] { part } }, from: lead, refused: true)).GetString()!;

        // One question to four places is four requests, whichever share a name.
        var ids = await Handed(lead, Part("雨天场"), Part("雨天场", "valley"), Part("晴天场"), Part(null));
        var places = new List<(string?, string?)>();
        foreach (var id in ids) places.Add(await PlaceOf(id));
        Assert.Equal([("camp", "雨天场"), ("valley", "雨天场"), ("camp", "晴天场"), ("camp", null)], places);
        Assert.Contains(ids[0], await Refused(Part("雨天场")));
        await Refused(Part("雨天场", repository: "lib"));
        await Refused(Part("雨/天"));
        Assert.Contains("雨天场", await Refused(Part("雨天场", "valley", "rides")));

        Assert.Equal(("camp", "雨天场"), At((await Delegate("d1")).Start));
        await using var inside = await Lead("d1", Events);
        Assert.Equal(("camp", "雨天场"), await PlaceOf(Assert.Single(await Handed(inside, Part(null, brief: "哪里能避雨？")))));
        Assert.Equal(("camp", null), await PlaceOf(Assert.Single(await Handed(inside, Part(null, "camp", brief: "几点收场？")))));
    }

    [Fact]
    public async Task A_repository_s_request_sends_a_part_to_a_room_of_its_workspace_as_work_with_no_repository()
    {
        await RegisterSite();
        var task = await Open(repository: "site");
        var part = Id((await Ask("split", new { task, children = new[] { new { title = "来信", brief = Page, role = "writer", room = "读者来信" } } }, seat: "desktop"))[0]);
        Assert.Equal(("web", "读者来信"), await PlaceOf(part));
        Assert.Equal(("web", "读者来信"), At((await Delegate("d1")).Start));
    }

    [Fact]
    public async Task A_room_belongs_to_the_workspace_named_or_to_the_one_its_opener_works_in()
    {
        Assert.Contains("workspace", (await Ask("open", new { brief = Words, room = "水鸟" }, seat: "desktop", refused: true)).GetString());
        await Ask("open", new { brief = Words, workspace = "web", repository = "lib", room = "水鸟" }, seat: "desktop", refused: true);
        await using var talking = await Placed("talk", [.. new Place("湖区").Names]);
        Assert.Equal(("湖区", "水鸟"), await PlaceOf(Id(await Ask("open", new { brief = Words, room = " 水鸟 " }, from: talking))));
    }
}
