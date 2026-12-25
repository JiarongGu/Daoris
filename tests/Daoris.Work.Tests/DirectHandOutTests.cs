using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// A conversation the person opened with one agent hands work out and gets it back there, while the two go on talking. No task stands for the
// conversation, and nobody carries an answer over.
public sealed partial class BoardTests
{
    async Task Talking(string? repository = null, IReadOnlyList<KeptFile>? files = null, string? room = null) => await Fact(
        new SessionFact.Requested("talk", "writer", new("lake", repository, room), "/desk/talk", "周日带孩子去看水鸟，先聊聊怎么安排。", null) { From = Person, Files = files });

    Task<Handle> Talker(params string[] delegates) => Seated("talk", [Scope.Workspace("lake").Name], delegates);

    // The next words Work sends the conversation. They wait for its next turn, so what it is saying now is finished first.
    async Task<Message> Home()
    {
        var call = await Take(runtime, Say);
        var words = call.Message.Message;
        Assert.Equal(("talk", "next"), (words.Subject, (words.Attrs["delivery"] as Value.Text)?.V));
        await Receive(call);
        return words;
    }

    int Said() => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == Say);

    [Fact]
    public async Task A_conversation_hands_work_out_gets_each_answer_as_it_comes_and_sends_one_on_with_what_it_asked()
    {
        await StartRecords();
        await Talking();
        await using var talk = await Talker(Events, Rides);
        var ids = (await Ask("split", new { children = Delegations }, from: talk)).EnumerateArray().Select(Id).ToArray();
        var (brief, _) = await Delegate("d1");
        // Whoever has it knows whom to ask while it works.
        Assert.StartsWith("[session:talk]\n雨天场几点在哪儿集合、几点散场？", brief);
        Assert.Contains("ask session \"talk\"", brief);
        await Delegate("d2");
        Assert.Equal(ids, (await Ask("status", new { }, from: talk)).EnumerateArray().Select(Id));

        await Restart();
        await PartBack("d1", "17:45 集合。要不要写上带伞？");
        var first = await Home();
        Assert.Contains($"Task {ids[0]} (活动安排): events in camp, run by d1, replied:\n17:45 集合。要不要写上带伞？", first.Body);
        Assert.Contains($"[Still out]\nTask {ids[1]} (接驳安排): rides in valley, working.", first.Body);
        await PartBack("d2", failed: "the driver could not sign in");
        var second = await Home();
        Assert.Contains("the driver could not sign in", second.Body);
        Assert.DoesNotContain("Still out", second.Body);

        // The same assignment goes on with the answer, and comes back to the same place.
        await Ask("redirect", new { task = ids[0], text = "要写。" }, from: talk);
        var again = await Begin(await Room("d1b"), "d1b", room: "d1b");
        Assert.Contains("要写。", again);
        Assert.Contains("要不要写上带伞", again);
        await PartBack("d1b", "17:45 集合，请带伞。");
        Assert.Contains("17:45 集合，请带伞。", (await Home()).Body);
        Assert.Equal(("done", 2, 0), (await Status(ids[0]), Openings(), Sent("task.checking@1") - 2));
        // The record tells which conversation it was handed out from.
        Assert.Contains((await Ask("record", new { about = "活动安排" })).GetProperty("entries").EnumerateArray(),
            e => e.TryGetProperty("conversation", out var from) && from.GetString() == "talk");
    }

    [Fact]
    public async Task The_person_hands_out_from_a_conversation_and_its_agent_learns_what_was_asked_with_the_answer()
    {
        await Talking();
        object[] part = [new { title = "鸟喙", brief = "鸭子的嘴为什么是扁的？", role = "guide" }];
        await Ask("split", new { session = "nobody", children = part }, refused: true);
        await Ask("split", new { session = "talk", task = "1", children = part }, refused: true);
        // Nobody else's conversation is an agent's to hand out from.
        await using (var other = await Lead("other", Events)) await Ask("split", new { session = "talk", children = Delegations[..1] }, from: other, refused: true);
        var id = Id((await Ask("split", new { session = "talk", children = part }, seat: "desktop")).EnumerateArray().Single());
        Assert.StartsWith("鸭子的嘴为什么是扁的？", (await Delegate("d1")).Brief);
        await Ask("split", new { session = "talk", children = part }, seat: "desktop", refused: true);
        await PartBack("d1", "方便滤水。");
        var home = await Home();
        Assert.Contains("[Handed out here by person]\n鸭子的嘴为什么是扁的？", home.Body);
        Assert.Contains("方便滤水。", home.Body);
        // The person can hand out from a role that cannot, and that role has no redirect.
        Assert.Contains($"call redirect with task {id}, if you have the tool. Otherwise tell the person, who can change the task.", home.Body);
        Assert.Equal("lake", (await Ask("status", new { task = id })).GetProperty("workspace").GetString());
    }

    [Fact]
    public async Task What_comes_back_while_a_conversation_is_stopped_waits_for_it_across_a_restart_and_is_given_once()
    {
        await Talking();
        await using var talk = await Talker(Events, Rides);
        await Ask("split", new { children = Delegations }, from: talk);
        await Delegate("d1");
        await Delegate("d2");
        await Fact(new SessionFact.Became("talk", SessionState.Stopped));
        await PartBack("d1", "17:45 集合。");
        await Restart();
        clock.Now += FakeClock.Retry * 4;
        await Ask("board", new { repository = "lib" });
        Assert.Equal(0, Said());
        await Fact(new SessionFact.Became("talk", SessionState.WaitingOnPerson));
        Assert.Contains("17:45 集合。", (await Home()).Body);
        // One that is over takes nothing more. The result stays with the work.
        await Fact(new SessionFact.Closed("talk", "聊完了。"));
        await PartBack("d2", "20:05 西口。");
        await Ask("board", new { repository = "lib" });
        Assert.Equal(1, Said());
        await Ask("split", new { session = "talk", children = Delegations }, refused: true);
    }

    [Fact]
    public async Task A_part_the_person_stops_is_told_to_its_conversation_and_one_the_agent_stops_is_not()
    {
        await Talking();
        await using var talk = await Talker(Events, Rides);
        var ids = (await Ask("split", new { children = Delegations }, from: talk)).EnumerateArray().Select(Id).ToArray();
        await Delegate("d1");
        await Delegate("d2");
        foreach (var (id, session, by) in new[] { (ids[0], "d1", talk), (ids[1], "d2", null) })
        {
            await Ask("stop", new { task = id }, from: by, seat: by is null ? "desktop" : null);
            await Answer(runtime, await Take(runtime, Stop), new(CarriedOut, session));
            await PartBack(session, failed: "stopped");
        }
        var told = await Home();
        Assert.Contains($"Task {ids[1]}", told.Body);
        Assert.Contains("stopped by the person", told.Body);
        Assert.Equal(1, Said());
        object after = new { title = "通知", brief = "写一份通知。", role = "events", workspace = "camp", tasks = new[] { ids[1] } };
        Assert.Contains("with redirect first, if you have the tool", (await Ask("split", new { children = new[] { after } }, from: talk, refused: true)).GetString());
    }

    [Fact]
    public async Task A_part_that_waits_for_words_is_told_to_its_conversation_after_it_was_asked_itself()
    {
        await Talking();
        await using var talk = await Talker(Events);
        var id = Id((await Ask("split", new { children = Delegations[..1] }, from: talk)).EnumerateArray().Single());
        await Delegate("d1");
        await Turn("talk", "已经去问了。");
        await Turn("d1", "雨天在哪儿集合？");
        var reminder = await Word();
        Assert.Equal("d1", reminder.Message.Message.Subject);
        await Turn("d1", "还差一个决定：雨天在哪儿集合？", input: reminder);
        var told = await Word();
        Assert.Equal("talk", told.Message.Message.Subject);
        Assert.Contains(id, told.Message.Message.Body);
        Assert.Contains("雨天在哪儿集合", told.Message.Message.Body);
    }

    [Fact]
    public async Task Files_the_person_gave_in_a_conversation_and_those_an_answer_brought_go_on_by_name()
    {
        await Talking(files: [Sheet]);
        await using var talk = await Talker(Events, Rides);
        await Ask("split", new { children = new[] { new { title = "活动安排", brief = "几点集合？", role = "events", workspace = "camp", materials = new[] { Sheet.Name } } } }, from: talk);
        Assert.Equal([Sheet.Path], Going((await Delegate("d1")).Start));
        var plan = new KeptFile("成果/安排.docx", "results/d1/7/成果/安排.docx", 5);
        await Fact(new SessionFact.Closed("d1", "写好了。") { Files = [plan] });
        await RoomBack("d1");
        Assert.Equal([plan.Path], Going(await Home()));
        await Ask("split", new { children = new[] { new { title = "接驳安排", brief = "搭哪班车？", role = "rides", workspace = "valley", materials = new[] { plan.Name } } } }, from: talk);
        Assert.Equal([plan.Path], Going((await Delegate("d2")).Start));
        // A text or a file can come with the request itself, and goes to the parts that name it.
        await Ask("split", new
        {
            session = "talk", materials = new object[] { new { name = "潮汐.txt", text = "低潮 05:40" }, new { name = NewSheet.Name } },
            children = new[] { new { title = "潮汐", brief = "几点到？", role = "guide", materials = new[] { "潮汐.txt", NewSheet.Name } } },
        }, seat: "desktop", file: NewSheet);
        var (words, given) = await Delegate("d3");
        Assert.Contains("低潮 05:40", words);
        Assert.Equal([NewSheet.Path], Going(given));
    }

    // In a repository the part gets its own copy there and its own checks, for a conversation has no line of commits to take it into.
    [Fact]
    public async Task A_conversation_in_a_repository_hands_out_work_there_with_a_copy_of_its_own()
    {
        await Talking("lib");
        var part = (await Ask("split", new { session = "talk", children = new[] { new { title = "页脚", brief = "改页脚。", role = "maker" } } })).EnumerateArray().Single();
        Assert.Equal(("lib", "line", false, "talk"), (part.GetProperty("repository").GetString(), part.GetProperty("branch").GetString(),
            part.GetProperty("within").GetBoolean(), part.GetProperty("conversation").GetString()));
        Assert.Equal(JsonValueKind.Null, part.GetProperty("parent").ValueKind);
        Assert.Contains(Team.PartLanding, (await OfferedCopy("one")).Message.Message.Body);
    }

    [Fact]
    public async Task What_a_conversation_in_a_room_hands_out_stays_in_that_room_or_goes_to_the_one_it_names()
    {
        await Talking(room: "水鸟");
        var parts = (await Ask("split", new { session = "talk", children = new object[]
        {
            new { title = "鸟喙", brief = "嘴为什么是扁的？", role = "guide" }, new { title = "来信", brief = "回这封信。", role = "guide", room = "读者来信" },
        } }, seat: "desktop")).EnumerateArray().Select(Id).ToArray();
        Assert.Equal([("lake", "水鸟"), ("lake", "读者来信")], [await PlaceOf(parts[0]), await PlaceOf(parts[1])]);
    }

    async Task<Read> OfferedCopy(string lease)
    {
        await HandOff(await Take(copies, CopiesService.Take), lease);
        return await Take(runtime, Start);
    }
}
