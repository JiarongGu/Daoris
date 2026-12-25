using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// Unfinished work goes on in somebody else's hands (note 226): the same task with its room, its words and what it owes, and nobody takes it unasked.
public sealed partial class BoardTests
{
    static string? Carried(Message start, string name) => (start.Attrs[name] as Value.Text)?.V;

    // The one who has it is asked to stop, and does.
    async Task LetGo(string session)
    {
        var stop = await Take(runtime, Stop);
        Assert.Equal(session, stop.Message.Message.Subject);
        await Fact(new SessionFact.Closed(session, null, "stopped"));
        await Answer(runtime, stop, new(CarriedOut, session));
    }

    async Task<string> Written(string workspace, string companion, string session)
    {
        var task = Id(await Ask("open", new { title = "读书会通知", brief = Words, role = "writer", companion, workspace }, seat: "desktop"));
        await Begin(await Room(session), session, room: session);
        return task;
    }

    [Fact]
    public async Task Somebody_else_goes_on_in_the_same_room_with_every_word_and_the_experience_that_is_theirs()
    {
        const string Asks = "写好了前两句。三楼靠窗那间还是里间？", House = "以后每份预告固定落款「风过白桦」。", Own = "先读完再动笔。";
        await StartRecords();
        var task = await Written("lake", "c-1", "w1");
        await Ask("learn", new { task, audience = "project", text = House }, seat: "desktop");
        await Ask("learn", new { task, audience = "companion", text = "只记海棠自己的做法。" }, seat: "desktop");
        var other = await Written("reed", "c-2", "w0");
        await Ask("learn", new { task = other, audience = "companion", text = Own }, seat: "desktop");
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        await Receive(await Take(runtime, Say));
        await Turn("w1", Asks);

        // A name is all it takes. Nothing says who it was before, so nobody at all is refused.
        await Ask("reassign", new { task }, seat: "desktop", refused: true);
        var given = await Ask("reassign", new { task, companion = "c-2" }, seat: "desktop");
        Assert.Equal(("c-2", "writer"), (given.GetProperty("companion").GetString(), given.GetProperty("role").GetString()));
        await LetGo("w1");
        var start = await Take(runtime, Start);
        var words = start.Message.Message;
        Assert.Equal(("c-2", "writer", "w1"), (Carried(words, "companion"), Carried(words, "role"), Carried(words, "lease")));
        Assert.All((string[])[Words, Change, Asks, "session:w1", "c-1"], text => Assert.Contains(text, words.Body));
        // Being let go is no failure to tell the next one of.
        Assert.DoesNotContain("stopped before returning", words.Body);
        Assert.Equal([House, Own], Lessons(start).Select(l => l.Text).Order());
        await Begin(start, "w2", room: "w1");

        // It stays theirs, whoever starts it again, and the reader hears nothing of who had it.
        await Restart();
        await Fact(new SessionFact.Closed("w2", null, "the account ran out"));
        await Unheld(task, "ready");
        var staffed = Ask("claim", new { task }, seat: "desktop");
        var again = await Take(runtime, Start);
        Assert.Equal("c-2", Carried(again.Message.Message, "companion"));
        Assert.DoesNotContain("[Taking over", again.Message.Message.Body);
        await Begin(again, "w3", room: "w1");
        await staffed;
        await Fact(new SessionFact.Closed("w3", Notice));
        var read = (await Room("r1", reader: true)).Message.Message.Body;
        Assert.Contains(Change, read);
        Assert.DoesNotContain("c-1", read);
        // The record tells who gave it to whom.
        Assert.Contains((await Ask("record", new { task })).GetProperty("entries").EnumerateArray(), e => e.TryGetProperty("note", out var note)
            && note.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.Object && to.GetProperty("companion").GetString() == "c-2");
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("reassign")]
    public async Task A_writer_already_being_relieved_cannot_undo_the_persons_choice(string action)
    {
        var task = await Written("lake", "c-1", "w1");
        await using var writer = await Lead("w1", Target("lake", "guide"));
        if (action == "stop") await Ask(action, new { task }, seat: "desktop");
        else await Ask(action, new { task, companion = "c-2" }, seat: "desktop");
        // The stop has been sent but the writer has not closed yet.
        await Ask("reassign", new { role = "guide", companion = "c-3" }, from: writer, refused: true);
        await LetGo("w1");
        if (action == "reassign") Assert.Equal("c-2", Carried((await Take(runtime, Start)).Message.Message, "companion"));
        else await RoomBack("w1");
    }

    [Fact]
    public async Task A_writer_hands_its_own_work_on_without_a_second_task_or_a_press()
    {
        var task = await Written("lake", "c-1", "w1");
        await using var writer = await Lead("w1", Target("lake", "guide"));
        await Ask("reassign", new { role = "other" }, from: writer, refused: true);
        const string Progress = "前半已经写好，接着核对日期。";
        await Ask("reassign", new { role = "guide", companion = "c-2", text = Progress }, from: writer);
        await LetGo("w1");
        var next = await Take(runtime, Start);
        Assert.Equal((task, "guide", "c-2", "w1"), (next.Message.Message.Subject, Carried(next.Message.Message, "role"),
            Carried(next.Message.Message, "companion"), Carried(next.Message.Message, "lease")));
        Assert.Contains(Progress, next.Message.Message.Body);
        await Begin(next, "w2", room: "w1");
        await Ask("reassign", new { task, role = "guide" }, from: writer, refused: true);
        await Fact(new SessionFact.Closed("w2", Notice));
        var read = (await Room("r1", reader: true)).Message.Message.Body;
        Assert.Contains(Words, read);
        Assert.DoesNotContain(Progress, read);
    }

    [Fact]
    public async Task A_part_in_other_hands_still_answers_the_conversation_that_handed_it_out()
    {
        await Talking();
        await using var talk = await Talker(Events);
        var id = Id((await Ask("split", new { children = Delegations[..1] }, from: talk)).EnumerateArray().Single());
        await Delegate("d1");
        await Ask("reassign", new { task = id, role = "guide", companion = "c-2" }, seat: "desktop");
        // Closed before the first one had let go, Daoris goes on with that when it opens again.
        await Restart();
        await LetGo("d1");
        await Begin(await Take(runtime, Start), "d2", room: "d1");
        await PartBack("d2", "17:45 集合。", room: "d1");
        var home = await Home();
        Assert.Contains("17:45 集合。", home.Body);
        Assert.Contains("guide in camp, companion c-2, run by d2", home.Body);
        Assert.Equal(1, Said());
        // What is back is not taken up by anyone else.
        Assert.Contains("with redirect, if you have the tool", (await Ask("reassign", new { task = id, companion = "c-1" }, seat: "desktop", refused: true)).GetString());
    }

    [Fact]
    public async Task A_newcomer_sees_what_is_unfinished_where_it_works_and_takes_one_on_only_by_asking_for_it()
    {
        const string Moved = "地点改到三楼里间。", Half = "前两句写好了，还差报名方式。";
        var task = await Written("lake", "c-1", "w1");
        await Written("reed", "c-1", "w9");
        await Turn("w1", Half, ends: false);
        await Fact(new SessionFact.Closed("w1", null, "the account ran out"));
        await Unheld(task, "ready");
        await Fact(new SessionFact.Requested("talk", "host", new("lake"), "/desk/talk", "有什么没做完的？", null) { From = Person, Companion = "c-2" });
        await using var talk = await Talker();
        var starts = Starts();

        var list = await Listing(talk);
        Assert.Contains($"Task {task} (读书会通知)", list);
        Assert.Contains("the account ran out", list);
        Assert.DoesNotContain("w9", list);
        // One it may take on can be read first. Another project's cannot, and neither can a reader look round.
        Assert.Equal(task, Id(await Ask("status", new { task }, from: talk)));
        var elsewhere = Id((await Ask("board", new { workspace = "reed" })).EnumerateArray().Single());
        await Ask("status", new { task = elsewhere }, from: talk, refused: true);
        await Ask("reassign", new { task = elsewhere }, from: talk, refused: true);
        await using (var reader = await Seated("reading", [Scope.Workspace("lake").Name], []))
        {
            await Fact(new SessionFact.Requested("reading", "reader", new("lake"), "/desk/reading", "核对。", null) { Lease = "reading", ReadOnly = true });
            await Ask("status", new { unfinished = true }, from: reader, refused: true);
            await Ask("status", new { task }, from: reader, refused: true);
            await Ask("reassign", new { task }, from: reader, refused: true);
        }
        Assert.Equal(starts, Starts());

        // It takes the work for itself, as what it is here and not as whoever had it, with what the person told it, which counts for the reader too. It may not
        // send others where its role does not reach.
        await Ask("reassign", new { task, role = "guide" }, from: talk, refused: true);
        await Ask("reassign", new { task, text = Moved }, from: talk);
        var start = await Take(runtime, Start);
        Assert.Equal(("c-2", "host"), (Carried(start.Message.Message, "companion"), Carried(start.Message.Message, "role")));
        Assert.All((string[])["[session:talk]\n" + Moved, Half], text => Assert.Contains(text, start.Message.Message.Body));
        await Begin(start, "w2", room: "w1");
        Assert.Contains("w2", await Listing(talk));
        await Fact(new SessionFact.Closed("w2", Notice));
        Assert.Contains(Moved, (await Room("r1", reader: true)).Message.Message.Body);
        Assert.Contains("checking", await Listing(talk));
        await Ask("reassign", new { task }, from: talk, refused: true);
    }

    [Fact]
    public async Task Whoever_takes_work_on_keeps_the_role_it_had_only_by_naming_it_and_stays_who_they_are()
    {
        var task = await Written("lake", "c-1", "w1");
        await Fact(new SessionFact.Requested("talk", "finisher", new("lake"), "/desk/talk", "我来接。", null) { From = Person, Companion = "c-2" });
        await using var talk = await Talker();
        var given = await Ask("reassign", new { task, role = "writer" }, from: talk);
        Assert.Contains("separate session", given.GetProperty("next").GetString());
        Assert.False(given.TryGetProperty("brief", out _));
        Assert.Equal(("c-2", "writer"), (given.GetProperty("companion").GetString(), given.GetProperty("role").GetString()));
        await LetGo("w1");
        var start = (await Take(runtime, Start)).Message.Message;
        Assert.Equal(("c-2", "writer"), (Carried(start, "companion"), Carried(start, "role")));
    }

    // A draft, then a title in a later turn, with other words around them. None of it was handed back, and the person answered only the last of the first turn.
    [Fact]
    public async Task What_was_written_in_the_conversation_goes_along_whole_though_only_the_last_of_it_was_answered()
    {
        const string Draft = "草稿：周六下午两点半，三楼阅览室。", Asks = "要不要题名？", Title = "题名：风过白桦。", Which = "就用这个吗？";
        var task = await Written("lake", "c-1", "w1");
        await Turn("w1", Draft, ends: false);
        await Fact(new SessionFact.Entered("w1", new(20, Entry.Said, Asks)));
        await Fact(new SessionFact.Became("w1", SessionState.WaitingOnPerson));
        await PersonSays("w1", 21, "要，短一点。");
        await Fact(new SessionFact.TurnStarted("w1", 1, 2, 21));
        foreach (var (n, text) in new[] { (22, Title), (23, Which) }) await Fact(new SessionFact.Entered("w1", new(n, Entry.Said, text)));
        await Fact(new SessionFact.Became("w1", SessionState.WaitingOnPerson));
        await Ask("reassign", new { task, companion = "c-2", role = "finisher" }, seat: "desktop");
        await LetGo("w1");
        var words = (await Take(runtime, Start)).Message.Message.Body;
        // Each once and in the order it was said. What the person answered stands with the answer.
        Assert.All((string[])[Draft, Asks, "要，短一点。", Title, Which], text => Assert.Equal(2, words.Split(text).Length));
        Assert.True(words.IndexOf(Draft, StringComparison.Ordinal) < words.IndexOf(Title, StringComparison.Ordinal));
    }

    async Task<Handle> Conversing(string session, Place place, string role = "host", string? companion = "c-2", string? folder = null, params string[] delegates)
    {
        await Fact(new SessionFact.Requested(session, role, place, folder ?? "/desk/" + session, "有什么没做完的？", null) { From = Person, Companion = companion, Own = folder is null });
        return await Seated(session, [.. place.Names], delegates);
    }

    // Without a project a folder says where work belongs. That neither has a workspace makes no two folders one place.
    [Fact]
    public async Task Work_in_a_folder_belongs_to_that_folder_and_a_talk_without_any_place_sees_all_that_has_no_project()
    {
        async Task<string> In(string? folder, string? workspace = null) => Id(await Ask("open", Named(new { title = "一件", brief = $"{folder} {workspace} 的事。", role = "writer", folder, workspace }), seat: "desktop"));
        var (garden, club, nowhere, lake) = (await In("D:\\Garden"), await In("D:/Club/"), await In(null), await In("D:/Club", "lake"));
        async Task Sees(Handle from, string[] here, string[] elsewhere)
        {
            var list = await Listing(from);
            var board = (await Ask("board", new { }, from: from)).EnumerateArray().Select(Id).ToArray();
            foreach (var task in here)
            {
                Assert.Contains($"Task {task} ", list);
                Assert.Equal(task, Id(await Ask("status", new { task }, from: from)));
            }
            Assert.Equal(here.Order(), board.Order());
            foreach (var task in elsewhere)
            {
                Assert.DoesNotContain($"Task {task} ", list);
                await Ask("status", new { task }, from: from, refused: true);
                await Ask("reassign", new { task }, from: from, refused: true);
            }
        }
        await using (var talk = await Conversing("t1", new(), folder: "D:/Club")) await Sees(talk, [club], [garden, nowhere, lake]);
        await using (var talk = await Conversing("t2", new(), folder: "D:/Garden")) await Sees(talk, [garden], [club, nowhere, lake]);
        // A workspace is said by name, whatever folder the talk or the work is in.
        await using (var talk = await Conversing("t3", new("lake"), folder: "D:/Elsewhere")) await Sees(talk, [lake], [garden, club, nowhere]);
        // The assistant is in no folder and no project. It says of each where it is.
        await using var all = await Conversing("t4", new());
        await Sees(all, [garden, club, nowhere], [lake]);
        Assert.Contains("D:\\Garden", await Listing(all));
    }

    // Somebody of the same role is somebody else. Whom an agent may give work to is what split goes by.
    [Fact]
    public async Task An_agent_takes_work_for_itself_and_gives_it_to_others_only_as_it_may_hand_work_out()
    {
        var task = await Written("lake", "c-1", "w1");
        await using (var alone = await Conversing("t1", new("lake")))
            foreach (var who in new object[] { new { task, companion = "c-3" }, new { task, companion = "c-3", role = "host" }, new { task, companion = "c-3", role = "writer" }, new { task, role = "guide" } })
                await Ask("reassign", who, from: alone, refused: true);
        // One that is nobody in particular is its role, and any other role is somebody else.
        await using (var nobody = await Conversing("t2", new("lake"), companion: null)) await Ask("reassign", new { task, role = "writer" }, from: nobody, refused: true);
        await using var may = await Conversing("t3", new("lake"), delegates: Target("lake", "guide"));
        await Ask("reassign", new { task, companion = "c-3", role = "host" }, from: may, refused: true);
        var given = await Ask("reassign", new { task, companion = "c-3", role = "guide" }, from: may);
        Assert.Equal(("c-3", "guide"), (given.GetProperty("companion").GetString(), given.GetProperty("role").GetString()));
        await LetGo("w1");
        Assert.Equal("c-3", Carried((await Take(runtime, Start)).Message.Message, "companion"));
    }

    [Fact]
    public async Task A_project_lead_gives_a_part_of_its_own_line_to_whom_it_likes_as_it_splits_there()
    {
        var (task, holder) = await Staffed("parent");
        await using var lead = await Seated(holder, [Scope.Repository("lib").Name], []);
        var part = Id((await Ask("split", new { task, children = new[] { new { title = "Docs", brief = "Write the docs.", role = "maker" } } }, from: lead))[0]);
        await Ask("reassign", new { task = part, companion = "c-3", role = "fixer" }, from: lead);
        Assert.Equal("c-3", (await Ask("status", new { task = part })).GetProperty("companion").GetString());
    }

    [Fact]
    public async Task What_the_person_paused_stays_paused_until_the_person_or_whoever_may_resume_it_says_so()
    {
        var task = await Written("lake", "c-1", "w1");
        await Ask("pause", new { task }, seat: "desktop");
        await LetGo("w1");
        var starts = Starts();
        await using var talk = await Conversing("t1", new("lake"));
        Assert.Contains("paused", (await Ask("reassign", new { task, text = "我来接。" }, from: talk, refused: true)).GetString());
        var still = await Ask("status", new { task });
        Assert.True(still.GetProperty("paused").GetBoolean());
        Assert.Equal(("c-1", 1, starts), (still.GetProperty("companion").GetString(), still.GetProperty("notes").GetArrayLength(), Starts()));
        await Ask("resume", new { task }, seat: "desktop");
        Assert.Equal("c-1", Carried((await Take(runtime, Start)).Message.Message, "companion"));
    }

    // Why it stood still once says nothing of how it stands now.
    [Fact]
    public async Task The_list_gives_the_reason_work_stands_still_for_now_and_none_that_is_over()
    {
        const string Limit = "the account ran out", Broke = "the program fell over";
        var task = await Written("lake", "c-1", "w1");
        await using var talk = await Conversing("t1", new("lake"));
        async Task Again(string session)
        {
            var claim = Ask("claim", new { task }, seat: "desktop");
            await Begin(await Take(runtime, Start), session, room: "w1");
            await claim;
        }
        await Fact(new SessionFact.Closed("w1", null, Limit));
        await Unheld(task, "ready");
        Assert.Contains(Limit, await Listing(talk));
        await Again("w2");
        Assert.DoesNotContain(Limit, await Listing(talk));
        await Fact(new SessionFact.Closed("w2", null, Broke));
        await Unheld(task, "ready");
        var now = await Listing(talk);
        Assert.Contains(Broke, now);
        Assert.DoesNotContain(Limit, now);
        await Again("w3");
        await Fact(new SessionFact.Closed("w3", Notice));
        await Room("r1", reader: true);
        now = await Listing(talk);
        Assert.Contains("Version 1", now);
        Assert.DoesNotContain(Broke, now);
    }

    [Fact]
    public async Task Every_unfinished_piece_can_be_reached_page_by_page_and_one_that_is_gone_starts_again()
    {
        var tasks = new List<string>();
        for (var i = 1; i <= 26; i++) tasks.Add(Id(await Ask("open", new { title = $"第 {i} 件", brief = $"第 {i} 件。", role = "writer", workspace = "lake" }, seat: "desktop")));
        await Fact(new SessionFact.Requested("talk", "host", new("lake"), "/desk/talk", "有什么没做完的？", null) { From = Person, Companion = "c-2" });
        await using var talk = await Talker();
        static string[] Listed(string page) => [.. page.Split('\n').Where(l => l.StartsWith("- Task ", StringComparison.Ordinal)).Select(l => l.Split(' ')[2])];
        var first = await Listing(talk);
        var last = Listed(first)[^1];
        Assert.Equal(24, Listed(first).Length);
        Assert.Contains($"2 more", first);
        Assert.Contains($"after \"{last}\"", first);
        var rest = await Listing(talk, last);
        Assert.Equal(tasks.Order(), Listed(first).Concat(Listed(rest)).Order());
        Assert.DoesNotContain("more", rest.Split('\n')[^3]);
        Assert.Equal(Listed(first), Listed(await Listing(talk, "9999")));
        await Ask("status", new { unfinished = true, task = tasks[0] }, from: talk, refused: true);
        await Ask("status", new { after = tasks[0] }, from: talk, refused: true);
    }

    [Fact]
    public async Task A_change_in_a_repository_goes_on_in_its_own_checkout_and_a_retrospective_is_nobody_elses()
    {
        var (task, first) = await Staffed("one");
        await Ask("reassign", new { task, role = "fixer" }, seat: "desktop");
        await LetGo(first);
        Assert.Equal("fixer", Carried((await StartIn("one", later: true, role: "fixer")).Message.Message, "role"));
        Assert.Equal(1, store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == CopiesService.Take));
        var over = await Open("Other");
        await Ask("status", new { task = over, status = "abandoned" });
        var look = Id(await Ask("retrospective", new { repository = "lib", task = over, title = "Review", role = "editor" }, seat: "desktop"));
        await Ask("reassign", new { task = look, role = "fixer" }, seat: "desktop", refused: true);
    }

    async Task<string> Listing(Handle from, string? after = null)
    {
        var answer = await from.CallAsync(new(Act("status"), "caller") { Request = true, Deadline = clock.Now + FakeClock.Lease, Body = after is null ? """{"unfinished":true}""" : $$"""{"unfinished":true,"after":"{{after}}"}""" }).WaitAsync(until);
        return answer.Reply!.Message.Text!;
    }

    [Theory]
    [InlineData("paused")]
    [InlineData("stopped")]
    [InlineData("starting")]
    [InlineData("racing")]
    public async Task Work_that_stands_still_goes_on_at_once_with_whoever_it_is_given_to(string how)
    {
        var task = Id(await Ask("open", new { title = "读书会通知", brief = Words, role = "writer", companion = "c-1" }, seat: "desktop"));
        var room = "room";
        if (how == "starting") await Answer(runtime, await Room(), new(Refused, task) { Text = "No account is ready." });
        else if (how == "racing")
        {
            var out1 = await Room();
            await Ask("reassign", new { task, companion = "c-3" }, seat: "desktop");
            Assert.True(out1.Ended.IsCancellationRequested);
            Assert.Equal("c-3", Carried((await Take(runtime, Start)).Message.Message, "companion"));
        }
        else
        {
            await Begin(await Room(), "w1");
            await Ask(how == "paused" ? "pause" : "stop", new { task }, seat: "desktop");
            await LetGo("w1");
            if (how == "stopped")
            {
                await RoomBack("room");
                room = "room2";
            }
            await Unheld(task, "ready");
        }
        await Ask("reassign", new { task, companion = "c-2" }, seat: "desktop");
        var start = how == "stopped" ? await Room(room) : await Take(runtime, Start);
        Assert.Equal("c-2", Carried(start.Message.Message, "companion"));
        await Begin(start, "w2", room: room);
        Assert.Equal(("working", "w2"), Held(await Ask("status", new { task })));
    }
}
