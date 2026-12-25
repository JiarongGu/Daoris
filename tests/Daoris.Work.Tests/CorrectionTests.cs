using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// The person changes or takes back a message that still waits, and the work it was said for has already gone on with it: a part was handed out from it,
// another writer took the task over, or a reader has the result in hand. Whoever was given the first words or files goes on from what stands now, and
// nobody else hears of it.
public sealed partial class BoardTests
{
    const string North = "在北岸集合。", South = "改在南岸集合。", Stale = "(It answers what was asked before the latest change.)";

    // The person gives words and files to a session whose turn has not taken them.
    Task Queues(string session, int entry, string text, params KeptFile[] files) => Fact(new SessionFact.Entered(session,
        new(entry, Entry.Message, text, From: Person) { Seat = "desktop", Files = files.Length == 0 ? null : files }));

    static object Counts(params string[] materials) => new { title = "活动安排", brief = "按表核对集合时间。", role = "events", workspace = "camp", materials };
    static readonly object Ride = new { title = "接驳安排", brief = "搭哪班车？", role = "rides", workspace = "valley" };

    // Every word Work has sent a session, whoever it was for.
    Message[] Says(string? session = null) => [.. store.Broadcasts(0, long.MaxValue).Where(m => m.Kind == Say).Select(m => store.Get(m.Seq)!.Message)
        .Where(m => session is null || m.Subject == session)];

    // Work has nothing left to do for what is on record.
    async Task Quiet()
    {
        for (var i = 0; i < 3; i++) await Ask("board", new { repository = "lib" });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_file_taken_back_after_it_was_handed_on_is_replaced_for_the_part_that_has_it_alone(bool restart)
    {
        var task = await OpenWithSheet();
        await Begin(await Room(), "lead");
        await Holds(task, "lead");
        await using var lead = await Lead("lead", Events, Rides);
        await Queues("lead", 4, "用这张新表。", NewSheet);
        var ids = (await Ask("split", new { task, children = new[] { Counts(Sheet.Name), Ride } }, from: lead)).EnumerateArray().Select(Id).ToArray();
        Assert.Equal([NewSheet.Path], Going((await Delegate("d1")).Start));
        await Delegate("d2");
        // The wrong file. Whoever has it is told and given the one that stands.
        if (restart) await Detach();
        await Fact(new SessionFact.Unsaid("lead", 4));
        if (restart) await StartWork(bus.Attach(work.Consumer));
        var call = await Take(runtime, Say);
        var told = call.Message.Message;
        Assert.Equal(("d1", null), (told.Subject, (told.Attrs["delivery"] as Value.Text)?.V));
        Assert.Contains("[表.xlsx, version 2, no longer stands. This does]", told.Body);
        Assert.Contains($"[Material 表.xlsx, version 1, from person]\nOpen the file at {Sheet.Place}\n", told.Body);
        Assert.Equal([Sheet.Path], Going(told));
        await Receive(call);
        await Fact(new SessionFact.Taken("d1", 5));
        await Restart();
        await Quiet();
        Assert.Single(Says());

        // What it gives back names the file it went by in the end.
        Assert.Equal([1], (await Ask("status", new { task = ids[0] })).GetProperty("materials").EnumerateArray().Select(m => m.GetProperty("revision").GetInt32()));
        await PartBack("d1", "七点半集合。");
        await PartBack("d2", "搭首班车。");
        var home = (await Take(runtime, Say)).Message.Message.Body;
        Assert.Contains("received 表.xlsx, version 1, replied:\n七点半集合。", home);
        Assert.DoesNotContain("before the latest change", home);
    }

    [Fact]
    public async Task An_answer_given_from_a_file_since_taken_back_says_so_to_the_lead_at_work_its_successor_and_the_reader()
    {
        var task = await OpenWithSheet();
        await Begin(await Room(), "lead");
        await Holds(task, "lead");
        await using var lead = await Lead("lead", Events, Rides);
        await Queues("lead", 4, "用这张新表。", NewSheet);
        var ids = (await Ask("split", new { task, children = new[] { Counts(Sheet.Name) } }, from: lead)).EnumerateArray().Select(Id).ToArray();
        await Delegate("d1");
        await PartBack("d1", "八点集合。");
        Assert.DoesNotContain(Stale, await Told("lead"));

        await Fact(new SessionFact.Unsaid("lead", 4));
        var call = await Take(runtime, Say);
        var told = call.Message.Message;
        // It waits for the next turn, like the answer it is about. The lead was never given the file, and is not now.
        Assert.Equal(("lead", "next"), (told.Subject, (told.Attrs["delivery"] as Value.Text)?.V));
        Assert.Contains($"Task {ids[0]} (活动安排) answered from what stood before.", told.Body);
        Assert.Contains("表.xlsx, version 2", told.Body);
        Assert.Empty(Going(told));
        await Receive(call, 7);
        await Fact(new SessionFact.TurnStarted("lead", 1, 2, 7));
        await Quiet();
        Assert.Equal(2, Says("lead").Length);

        // The same request can go out again, for the answer on hand is no answer to it.
        await Ask("split", new { task, children = new[] { Counts(Sheet.Name) } }, from: lead);
        Assert.Equal([Sheet.Path], Going((await Delegate("d3")).Start));
        await Yielded(said: "等新的核对。");
        await PartBack("d3", "七点半集合。");
        var next = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains($"八点集合。\n{Stale}", next);
        Assert.DoesNotContain($"七点半集合。\n{Stale}", next);
        await Fact(new SessionFact.Closed("lead2", Notice));
        var read = (await Room("r1", reader: true)).Message.Message;
        Assert.Contains($"八点集合。\n{Stale}", read.Body);
        Assert.Equal([Sheet.Path], Going(read));
    }

    [Fact]
    public async Task A_part_that_went_on_from_a_colleague_s_answer_hears_that_the_answer_went_by_what_the_person_took_back()
    {
        var task = await OpenWithSheet();
        await Begin(await Room(), "lead");
        await Holds(task, "lead");
        await using var lead = await Lead("lead", Events, Rides);
        await Queues("lead", 4, "用这张新表。", NewSheet);
        var ids = (await Ask("split", new { task, children = new[] { Counts(Sheet.Name), Asking(Ride, "活动安排") } }, from: lead)).EnumerateArray().Select(Id).ToArray();
        await Delegate("d1");
        await PartBack("d1", "八点集合。");
        Assert.Contains("八点集合。", (await Delegate("d2")).Brief);
        await Fact(new SessionFact.Unsaid("lead", 4));
        var told = (await Carried(2)).ToDictionary(m => m.Subject, m => m.Body);
        Assert.All(["lead", "d2"], who => Assert.Contains($"Task {ids[0]} (活动安排) answered from what stood before.", told[who]));
        // Only the one that handed it out can send it on.
        Assert.Contains("with redirect, if you have the tool,", told["lead"]);
        Assert.DoesNotContain("redirect", told["d2"]);
        await Quiet();
        Assert.Equal(2, Says().Length);
    }

    // A writer that was stopped leaves words waiting in its conversation. The next one started with them.
    async Task<string> TakenOver()
    {
        var task = await OpenWithSheet();
        await Begin(await Room(), "w1");
        await Holds(task, "w1");
        await Queues("w1", 4, North, NewSheet);
        await Queues("w1", 5, "带上无人机。");
        await Ask("pause", new { task }, seat: "desktop");
        await Command(Stop, "w1");
        await Fact(new SessionFact.Became("w1", SessionState.Stopped));
        while (Held(await Ask("status", new { task })).Item2 is not null) await Task.Yield();
        await Ask("resume", new { task }, seat: "desktop");
        var given = await Begin(await Take(runtime, Start), "w2");
        Assert.Contains(North, given);
        await Holds(task, "w2");
        return task;
    }

    [Fact]
    public async Task Whoever_took_the_task_over_and_its_helper_hear_what_the_person_changed_in_the_first_conversation()
    {
        var task = await TakenOver();
        await StartHelper("w2", "h2", "room", "writer");
        await Fact(new SessionFact.Revised("w1", 4, South));
        var told = await Carried(2);
        Assert.Equal(["w2", "h2"], told.Select(m => m.Subject));
        Assert.All(told, m =>
        {
            Assert.Contains($"[The person changed this]\n{North}{Of(South)}", m.Body);
            // The file came with both and has not changed, so it is not sent again.
            Assert.Empty(Going(m));
        });
        await Fact(new SessionFact.Unsaid("w1", 5));
        Assert.All(await Carried(2), m => Assert.Contains("[The person took this back]\n带上无人机。", m.Body));
        await Quiet();
        Assert.Equal((4, 0), (Says().Length, Says("w1").Length));
        // One that hands back before it read them submits nothing, and the next goes on from what stands.
        await Fact(new SessionFact.Closed("h2", "看过了。"));
        await Fact(new SessionFact.Closed("w2", Notice));
        var next = await Begin(await Take(runtime, Start), "w3");
        Assert.Contains(Of($"{South}\n[New versions given: {Sheet.Name}]"), next);
        Assert.DoesNotContain(North, next);
        Assert.DoesNotContain("无人机", next);
        Assert.Equal(0, Sent("task.checking@1"));
        Assert.Equal("working", await Status(task));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_result_in_its_reader_s_hands_goes_back_to_a_writer_when_the_words_it_was_made_from_change(bool overtakes)
    {
        var task = await TakenOver();
        Read reading;
        if (overtakes)
        {
            // The change is made in the moment the writer hands back, before anyone reads it.
            await Detach();
            await Fact(new SessionFact.Closed("w2", Notice));
            await Fact(new SessionFact.Revised("w1", 4, South));
            await StartWork(bus.Attach(work.Consumer));
            reading = await Take(runtime, Start);
        }
        else
        {
            await Fact(new SessionFact.Closed("w2", Notice));
            var read = await Room("r1", reader: true);
            Assert.Contains(North, await Begin(read, "r1", reader: true));
            await Fact(new SessionFact.Revised("w1", 4, South));
            Read[] both = [(await runtime.ReadAsync(until))!, (await runtime.ReadAsync(until))!];
            // A verdict on the old words that is already on its way decides nothing.
            await Fact(new SessionFact.Closed("r1", Passing, Reader: Clean));
            await Answer(runtime, both.Single(r => r.Message.Message.Kind == Stop), new(CarriedOut, "r1"));
            await RoomBack("r1");
            reading = both.Single(r => r.Message.Message.Kind == Start);
        }
        var again = await Begin(reading, "w3");
        Assert.Contains(South, again);
        Assert.DoesNotContain(North, again);
        if (!overtakes) Assert.Contains($"[This draft was handed back before the latest change.", again);
        await Holds(task, "w3");
        await Fact(new SessionFact.Closed("w3", "南岸见。"));
        var asked = await Begin(await Room("r2", reader: true), "r2", reader: true);
        Assert.Contains(South, asked);
        Assert.DoesNotContain(North, asked);
        await Fact(new SessionFact.Closed("r2", Passing, Reader: Clean));
        await RoomBack("r2");
        await RoomBack("room");
        Assert.Equal(("done", "南岸见。"), (await Status(task), (await Ask("status", new { task })).GetProperty("draft").GetProperty("text").GetString()));
    }

    [Fact]
    public async Task Parts_on_a_project_s_line_hear_each_time_the_words_they_serve_change_and_the_one_who_split_them_reads_it_where_it_was_said()
    {
        var (task, holder) = await Staffed("root");
        var line = $"daoris/{branches.Single()}";
        await Queues(holder, 4, North);
        await using var lead = await Agent(holder);
        await Ask("split", new { children = Parts }, from: lead);
        Assert.All(await OnLine(line, "a", "b"), brief => Assert.Contains(Of(North), brief));
        await Fact(new SessionFact.Revised(holder, 4, "在东岸集合。"));
        var told = await Carried(2);
        Assert.Equal(["a", "b"], told.Select(m => m.Subject).Order());
        // Said another way twice, and told from what each was last given.
        await Fact(new SessionFact.Revised(holder, 4, South));
        Assert.All(await Carried(2), m => Assert.Contains($"[The person changed this]\n在东岸集合。{Of(South)}", m.Body));
        await Quiet();
        Assert.Empty(Says(holder));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_submission_made_from_words_the_person_changes_is_let_go_and_written_again(bool accepted)
    {
        var (task, first) = await Staffed("used");
        await Queues(first, 4, North);
        await Ask("pause", new { task }, seat: "desktop");
        await Command(Stop, first);
        await Fact(new SessionFact.Became(first, SessionState.Stopped));
        while (Held(await Ask("status", new { task })).Item2 is not null) await Task.Yield();
        await Ask("resume", new { task }, seat: "desktop");
        var second = await StartIn("used", Brief + Of(North), later: true);
        await Began(second, "w2", "used");
        await Holds(task, "w2");
        await Fact(new SessionFact.Closed("w2"));
        var proof = await Take(delivery, "delivery.prove@1");
        if (accepted) await Answer(delivery, proof, new("delivery.accepted@1", task));
        await Fact(new SessionFact.Unsaid(first, 4));
        while (Sent(Daoris.Delivery.DeliveryProtocol.Cancelled) == 0) await Quiet();
        if (!accepted) await Answer(delivery, proof, new("delivery.accepted@1", task));
        await Restart();
        Assert.Equal(1, Sent(Daoris.Delivery.DeliveryProtocol.Cancelled));
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Message.Message.Re, Body = "readyToLand" });
        var again = (await StartIn("used", Brief, later: true)).Message.Message.Body;
        Assert.DoesNotContain(North, again);
    }

    [Fact]
    public async Task Words_changed_while_a_start_that_carries_them_is_on_its_way_reach_the_session_it_starts()
    {
        await Talking(files: [Sheet]);
        await using var talk = await Talker(Events, Rides);
        await Queues("talk", 4, "用这张新表。", NewSheet);
        await Ask("split", new { children = new[] { Counts(Sheet.Name) } }, from: talk);
        var start = await Room("d1");
        Assert.Equal([NewSheet.Path], Going(start.Message.Message));
        await Fact(new SessionFact.Unsaid("talk", 4));
        await Begin(start, "d1", room: "d1");
        Assert.Equal([Sheet.Path], Going(await Command(Say, "d1")));
    }

    [Fact]
    public async Task A_conversation_hears_once_that_an_answer_it_has_went_by_a_file_the_person_took_back()
    {
        await Talking();
        await using var talk = await Talker(Events, Rides);
        await Queues("talk", 4, "按这张表。", Sheet);
        var ids = (await Ask("split", new { children = new[] { Counts(Sheet.Name), Ride } }, from: talk)).EnumerateArray().Select(Id).ToArray();
        await Delegate("d1");
        await Delegate("d2");
        await PartBack("d1", "八点集合。");
        await PartBack("d2", "搭首班车。");
        await Home();
        await Home();
        await Fact(new SessionFact.Unsaid("talk", 4));
        var told = await Home();
        Assert.Contains("[表.xlsx, version 1, no longer stands, and nothing takes its place]", told.Body);
        Assert.Contains($"Task {ids[0]} (活动安排) answered from what stood before.", told.Body);
        Assert.Empty(Going(told));
        await Restart();
        await Quiet();
        Assert.Equal(3, Said());
        // Sent on, it goes by what stands now, and its new answer is an answer again.
        await Ask("redirect", new { task = ids[0], text = "不用表了，按上次的时间。" }, from: talk);
        var again = await Room("d1b");
        Assert.Empty(Going(again.Message.Message));
        await Begin(again, "d1b", room: "d1b");
        await PartBack("d1b", "七点半集合。");
        Assert.DoesNotContain("before the latest change", (await Home()).Body);
    }

    [Fact]
    public async Task The_record_and_the_board_count_the_versions_of_a_file_alike_after_the_conversation_took_one_back()
    {
        await StartRecords();
        await Talking(files: [Sheet]);
        await using var talk = await Talker(Events, Rides);
        await Queues("talk", 4, "用这张新表。", NewSheet);
        var id = Id((await Ask("split", new { children = new[] { Counts(Sheet.Name) } }, from: talk)).EnumerateArray().Single());
        await Delegate("d1");
        await Fact(new SessionFact.Unsaid("talk", 4));
        await Carried(1);
        await Ask("redirect", new { task = id, text = "这张才对。", materials = new[] { new { name = Sheet.Name, text = "七点半" } } }, seat: "desktop");
        static int Revision(JsonElement holder) => Assert.Single(holder.GetProperty("materials").EnumerateArray()).GetProperty("revision").GetInt32();
        var change = Assert.Single((await Ask("record", new { workspace = "camp", about = "这张才对" })).GetProperty("entries").EnumerateArray());
        Assert.Equal((2, 2), (Revision(await Ask("status", new { task = id })), Revision(change.GetProperty("note"))));
    }

    [Fact]
    public async Task An_answer_overtaken_on_its_way_home_arrives_marked()
    {
        await Talking();
        await using var talk = await Talker(Events, Rides);
        await Queues("talk", 4, "按这张表。", Sheet);
        await Ask("split", new { children = new[] { Counts(Sheet.Name) } }, from: talk);
        await Delegate("d1");
        await Fact(new SessionFact.Closed("d1", "八点集合。"));
        var back = await Take(copies, CopiesService.Return);
        await Detach();
        await Fact(new SessionFact.Unsaid("talk", 4));
        await Answer(copies, back, new("copies.done@1", back.Message.Message.Subject));
        await StartWork(bus.Attach(work.Consumer));
        Assert.Contains(Stale, (await Home()).Body);
        await Quiet();
        Assert.Equal(1, Said());
    }

    [Fact]
    public async Task Words_changed_and_put_back_before_anyone_heard_are_no_news()
    {
        await TakenOver();
        await Detach();
        await Fact(new SessionFact.Revised("w1", 4, South));
        await Fact(new SessionFact.Revised("w1", 4, North));
        await StartWork(bus.Attach(work.Consumer));
        await Quiet();
        Assert.Empty(Says());
    }

    [Fact]
    public async Task What_the_person_changes_before_anyone_else_was_given_it_is_told_to_nobody()
    {
        var task = await OpenWithSheet();
        await Begin(await Room(), "lead");
        await Holds(task, "lead");
        await using var lead = await Lead("lead", Events, Rides);
        await Ask("split", new { task, children = new[] { Counts(Sheet.Name) } }, from: lead);
        await Delegate("d1");
        await Queues("lead", 4, North, NewSheet);
        await Fact(new SessionFact.Revised("lead", 4, South));
        await Fact(new SessionFact.Unsaid("lead", 4));
        await Restart();
        await Quiet();
        Assert.Empty(Says());
    }
}
