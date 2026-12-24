using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// What a session is given to work from, and what an independent reader is given to judge it by: every word the person said about the
// work, whose words the rest are, and nothing its writers kept to themselves.
public sealed partial class BoardTests
{
    async Task Holds(string task, string session)
    {
        while (Held(await Ask("status", new { task })).Item2 != session) await Task.Yield();
    }

    // A writer ends its turn with something for the person to settle.
    async Task WaitsOnPerson(string session, int entry, string text)
    {
        await runtime.SendAdmittedAsync(new SessionFact.Entered(session, new(entry, Entry.Said, text)).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Became(session, SessionState.WaitingOnPerson).ToMessage());
    }

    async Task PersonSays(string session, int entry, string text) =>
        await runtime.SendAdmittedAsync(new SessionFact.Entered(session, new(entry, Entry.Message, text, From: Person) { Seat = "desktop" }).ToMessage());

    // A change during a reading stops that reader and starts the next writer, in either order.
    async Task<string> Rewritten(string task, string change, string reader, string writer)
    {
        await Ask("redirect", new { task, text = change }, seat: "desktop");
        Read[] both = [(await runtime.ReadAsync(until))!, (await runtime.ReadAsync(until))!];
        await Answer(runtime, both.Single(r => r.Message.Message.Kind == Stop), new(CarriedOut, reader));
        await RoomBack(reader);
        return await Begin(both.Single(r => r.Message.Message.Kind == Start), writer);
    }

    // The next session a repository task is claimed for, on whatever line its copy starts from: what it was given before the coverage.
    async Task<(string Text, Message Start)> Claimed(string task, string lease, string session)
    {
        var claiming = Ask("claim", new { task });
        var take = await Take(copies, CopiesService.Take);
        await HandOff(take, lease, JsonSerializer.Deserialize<CopyRequest>(take.Message.Message.Body, Wire)!.Branch);
        var start = await Take(runtime, Start);
        await Began(start, session, lease);
        await claiming;
        return (Written(start), start.Message.Message);
    }

    async Task Began(Read start, string session, string lease)
    {
        await runtime.SendAdmittedAsync(new SessionFact.Requested(session, "maker", new(), $"/agent-home/copies/{lease}", "", null)
            { Lease = lease }.ToMessage());
        await Answer(runtime, start, new(Started, session) { Attrs = Attrs.None.With("session", session) });
    }

    static string Written(Read start) => start.Message.Message.Body.Split("\n\nDependency coverage: ")[0];

    // The consumer Runtime opens for a session carries what its start said about it.
    async Task<Handle> Seated(string id, Message start)
    {
        var attrs = Attrs.None.With("session", id).With("place", Value.List(new Place((start.Attrs["workspace"] as Value.Text)?.V).Names));
        if (start.Attrs["reads"] is { } reads) attrs = attrs.With("reads", reads);
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("reader", attrs));
        return bus.Attach(child.Made!.Value);
    }

    // Every text in an answer, as its reader sees it.
    static string Texts(JsonElement answer) => answer.ValueKind switch
    {
        JsonValueKind.Object => string.Join("\n", answer.EnumerateObject().Select(p => Texts(p.Value))),
        JsonValueKind.Array => string.Join("\n", answer.EnumerateArray().Select(Texts)),
        JsonValueKind.String => answer.GetString()!,
        _ => "",
    };

    // The incident: a writer showed two signatures and asked which. "第二个" went on with the request; what it chose between did not.
    [Fact]
    public async Task A_person_s_short_answer_goes_on_with_the_question_it_answered_to_the_reader_the_next_writer_and_the_record()
    {
        const string Question = "初稿好了。落款用「苇间」还是「松枝」？", Short = "第二个。", Aside = "顺便把字放大。";
        await StartRecords();
        var task = await Leading("w1");
        await Holds(task, "w1");
        await WaitsOnPerson("w1", 3, Question);
        await Restart();
        await PersonSays("w1", 4, Short);
        await runtime.SendAdmittedAsync(new SessionFact.TurnStarted("w1", 1, 2, 4).ToMessage());
        // The writer is at work again, so this answers nothing.
        await runtime.SendAdmittedAsync(new SessionFact.Entered("w1", new(5, Entry.Said, "我先改落款。")).ToMessage());
        await PersonSays("w1", 6, Aside);

        var reading = await Drafted("w1", Notice, "r1");
        var again = await Rewritten(task, Change, "r1", "w2");
        foreach (var given in new[] { reading, again })
        {
            Assert.Matches($@"\n\[session:w1[^\]]*\]\n{Regex.Escape(Question)}\n\n\[person[^\]]*\]\n{Regex.Escape(Short)}\n", given);
            Assert.Equal(1, Times(given, Question));
            Assert.Contains(Of(Aside), given);
            Assert.DoesNotContain("我先改落款", given);
        }
        var page = await Ask("record", new { task, kind = "notes", about = "松枝" });
        var kept = Assert.Single(page.GetProperty("entries").EnumerateArray()).GetProperty("note");
        Assert.Equal((Person, Short), (kept.GetProperty("author").GetString(), kept.GetProperty("text").GetString()));
        // The writer's question is never the person's own words, whoever quotes it.
        await using var writer = await Plain("w2");
        Assert.False((await Ask("learn", new { task, audience = "project", text = "落款用「苇间」", why = "y" }, from: writer)).GetProperty("personSaid").GetBoolean());
    }

    // What the person writes on the task is part of the request wherever it stands: the writer that starts next, the one at work
    // and the check are all given it, whole and once.
    [Fact]
    public async Task What_the_person_notes_on_a_task_reaches_its_first_writer_the_one_at_work_and_the_check()
    {
        const string Early = "Keep the old spelling of {枝}.", While = "Leave the header alone.";
        var task = await Open();
        await Ask("note", new { task, text = Early }, seat: "desktop");
        var (first, _) = await Claimed(task, "one", "w1");
        Assert.Equal(Brief + Of(Early), first);
        await Ask("note", new { task, text = While }, seat: "desktop");
        Assert.Equal(While, await Told("w1"));
        await using (var writer = await Agent("w1")) await Ask("note", new { task, text = "Tried the old parser first." }, from: writer);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1").ToMessage());
        Assert.Equal(Brief + Of(Early) + Of(While), JsonElement.Parse((await Accept(task)).Body).GetProperty("brief").GetString());
    }

    // Words that arrived as the writer was finishing were read by nobody. Its result is not taken for the request as it now stands: the next writer
    // starts with them, once, wherever the work is.
    [Theory]
    [InlineData("project")]
    [InlineData("room")]
    [InlineData("conversation")]
    public async Task What_the_person_notes_and_the_writer_never_read_starts_the_next_one_with_it(string where)
    {
        const string Kept = "别改页眉。";
        string task;
        if (where == "project") await Claimed(task = await Open(), "one", "w1");
        else if (where == "room")
        {
            task = Id(await Ask("open", new { title = "观察卡", brief = Words, workspace = "花园", room = "水鸟" }, seat: "desktop"));
            await Begin(await Room("w1"), "w1", room: "w1");
        }
        else
        {
            await Talking();
            await using var talk = await Talker(Events);
            task = Id((await Ask("split", new { children = Delegations[..1] }, from: talk))[0]);
            await Delegate("w1");
        }
        await Holds(task, "w1");
        await Ask("note", new { task, text = Kept }, seat: "desktop");
        var said = await Take(runtime, Say);
        Assert.Equal(("w1", Kept), (said.Message.Message.Subject, said.Message.Message.Body));
        await Receive(said);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", "旧稿。").ToMessage());
        var next = (await Take(runtime, Start)).Message.Message;
        Assert.Equal((task, 1), (next.Subject, Times(next.Body, Of(Kept))));
        Assert.Contains("旧稿。", next.Body);
        Assert.Equal(0, Sent("task.checking@1"));
    }

    // A child on the parent's line serves the parent's request with words of its own, and can tell the two apart and who said which. It starts by
    // itself, and its answer goes back to the parent, whose submission is checked once as a whole. Neither the child nor that check is handed the
    // order to fix, the findings or the notes the parent's writer was working from.
    [Fact]
    public async Task A_child_split_during_a_fix_is_given_the_request_and_its_own_words_and_nothing_its_parent_s_writer_was_fixing()
    {
        const string Sum = "Sum", Answer = "Summed.", Direction = "Only the second paragraph.", Private = "Tried the old parser first.", Findings = "unit: 3 failed";
        var task = await Open();
        await Ask("redirect", new { task, text = Direction }, seat: "desktop");
        await Claimed(task, "parent", "w1");
        await using (var writer = await Agent("w1")) await Ask("note", new { task, text = Private }, from: writer);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1").ToMessage());
        var proof = await Accept(task);
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "fix", Text = Findings });
        var fix = await Take(runtime, Start);
        Assert.Contains(Findings, Written(fix));
        await Began(fix, "w2", "parent");
        await Holds(task, "w2");

        var line = $"daoris/{branches.Single()}";
        await using var lead = await Agent("w2");
        var child = (await Ask("split", new { task, children = Parts[1..] }, from: lead))[0];
        Assert.Equal(Sum, child.GetProperty("brief").GetString());
        var given = Assert.Single(await OnLine(line, "c1")).Split("\n\nDependency coverage: ")[0];
        Assert.EndsWith($"\n\n[session:w2]\n{Sum}", given);
        // The parent's request is closed off before the child's own words begin.
        Assert.Matches($@"task {task}[^\]]*\]\n\n\[session:w2\]", given);

        await runtime.SendAdmittedAsync(new SessionFact.Closed("c1", Answer).ToMessage());
        await Returned("c1");
        Assert.Contains(Answer, await Told("w2"));
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2").ToMessage());
        var checkedAs = JsonElement.Parse((await Accept(task)).Body).GetProperty("brief").GetString()!;
        Assert.Contains(Answer, checkedAs);
        foreach (var text in new[] { given, checkedAs })
        {
            foreach (var kept in new[] { Findings, Private, "Fix the failed checks" }) Assert.DoesNotContain(kept, text);
            Assert.Contains(Brief, text);
            Assert.Contains(Of(Direction), text);
        }
    }

    // A change reaches the session at work through Work. It still says whose change it is.
    [Fact]
    public async Task A_change_passed_to_a_session_at_work_says_whose_words_it_carries()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events);
        var part = Id((await Ask("split", new { task, children = Delegations[..1] }, from: lead))[0]);
        await Delegate("d1");
        await Ask("redirect", new { task = part, text = "只问雨天场。" }, from: lead);
        Assert.Equal(Value.Of("session:lead"), (await Command(Say, "d1")).Attrs["author"]);
        await Ask("redirect", new { task = part, text = "也问晴天场。" }, seat: "desktop");
        Assert.Equal(Value.Of(Person), (await Command(Say, "d1")).Attrs["author"]);
    }

    // The incident: a reader judged a rewritten notice with the record open. Its brief left out the first draft, the first
    // reader's findings and the writer's notes; the record handed it all three. It still finds the request it judges by, and the
    // project's earlier work whole.
    [Fact]
    public async Task A_reader_s_record_of_the_work_it_checks_holds_the_request_and_nothing_its_writers_or_earlier_readers_kept()
    {
        const string Doubt = "心里没底，先照旧稿写。", First = "周六下午两点，一楼小厅见，欢迎来坐坐。", Findings = "地点写错了：应是三楼阅览室。";
        await StartRecords();
        await Passed("lake", "去年的通知：请带一盏灯。", "w0", "r0");
        var task = await Leading("w1", "lake");
        await using (var writer = await Placed("w1", Scope.Workspace("lake").Name)) await Ask("note", new { task, text = Doubt }, from: writer);
        await Drafted("w1", First, "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", $$"""{"verdict":"fix","findings":"{{Findings}}"}""", Reader: Clean).ToMessage());
        await RoomBack("r1");
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        var rewrite = await Take(runtime, Start);
        await Begin(rewrite, "w2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice).ToMessage());
        var start = await Room("r2", reader: true);
        await Begin(start, "r2", reader: true);

        await using var reader = await Seated("r2", start.Message.Message);
        var page = await Ask("record", new { task }, from: reader);
        // It is told that this work's own history is left out, rather than that there is none.
        Assert.Equal(task, page.GetProperty("reads").GetString());
        var seen = Texts(page);
        foreach (var kept in new[] { Doubt, First, Findings, Notice }) Assert.DoesNotContain(kept, seen);
        Assert.Contains("三条活动记录", seen);
        Assert.Contains(Change, seen);
        foreach (var kind in new[] { "drafts", "findings", "verdicts" })
            Assert.Empty((await Ask("record", new { task, kind }, from: reader)).GetProperty("entries").EnumerateArray());
        Assert.Contains("请带一盏灯", Texts(await Ask("record", new { kind = "drafts" }, from: reader)));
        // The writer still reads its own work's history.
        await using var second = await Seated("w2", rewrite.Message.Message);
        Assert.Contains(Findings, Texts(await Ask("record", new { task }, from: second)));
        // A page the writer began does not go on to its reader as the writer would see it.
        var begun = await Ask("record", new { task, limit = 1 }, from: second);
        var next = await Ask("record", new { task, limit = 1, cursor = begun.GetProperty("cursor").GetString() }, from: reader);
        Assert.Contains(Change, Texts(next));
    }

    // An agent that writes the project's guidance while it works does not write the rules its own work is judged by: its reader
    // keeps the guidance as it stood, replaced or withdrawn by no one but the person. Later work is handed the new guidance.
    [Fact]
    public async Task A_reader_is_never_handed_the_guidance_an_agent_wrote_in_the_work_it_checks()
    {
        const string Settled = "每份通知写明散场时间。", Second = "每份通知附联系人。", Mine = "通知一律用两句话。", Loosened = "散场时间可以不写。";
        var before = await Leading("w0", "lake");
        await using (var earlier = await Plain("w0")) await Ask("learn", new { task = before, audience = "project", text = Second, why = "常有人问。" }, from: earlier);
        var settled = await Ask("learn", new { task = before, audience = "project", text = Settled, why = "人定的。" }, seat: "desktop");
        await OpenWork("lake");
        await Begin(await Room("room2"), "w1", room: "room2");
        var task = (await Ask("status", new { }, from: await Plain("w1"))).GetProperty("id").GetString()!;
        await using var writer = await Plain("w1");
        await Ask("learn", new { task, audience = "project", text = Mine, why = "我觉得更好。" }, from: writer);
        await Ask("learn", new { task, text = Loosened, why = "放不下。", replaces = Id(settled) }, from: writer);

        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Notice).ToMessage());
        Assert.Equal([Second, Settled], Lessons(await Room("r1", reader: true)).Select(l => l.Text));
        await OpenWork("lake");
        Assert.Equal([Second, Mine, Loosened], Lessons(await Room("room3")).Select(l => l.Text));
    }

    // Whatever Work puts in front of a session it can account for: whose it is and where it is kept. The reader's account names
    // the result it reads and holds nothing else of the writer's.
    [Fact]
    public async Task A_start_accounts_for_the_source_of_everything_in_it()
    {
        var task = (await Ask("open", new { title = "潮汐简讯", brief = Words, role = "writer", materials = new[] { Table } }, seat: "desktop")).GetProperty("id").GetString()!;
        var first = await Room();
        await Begin(first, "lead");
        await using var lead = await Lead("lead", Events);
        var part = Id((await Ask("split", new { task, children = Delegations[..1] }, from: lead))[0]);
        var asked = await Room("d1");
        await Begin(asked, "d1", room: "d1");
        await Yielded();
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        var again = await Take(runtime, Start);
        await Begin(again, "lead2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead2", Notice).ToMessage());
        var read = await Room("r1", reader: true);

        Assert.Equal([("request", Person, task), ("material", Person, "tides.csv")], Sources(first));
        Assert.Equal([("request", "session:lead", part)], Sources(asked));
        var common = new[] { ("request", Person, task), ("reply", "session:d1", part), ("material", Person, "tides.csv") };
        // The writer goes on from the lead's last words. The independent reader works from the submission instead.
        Assert.Equal([.. common, ("left", "session:lead", task)], Sources(again));
        Assert.Equal([.. common, ("result", "session:lead2", task)], Sources(read));
    }

    static readonly object Table = new { name = "tides.csv", text = Tides };

    static (string, string?, string?)[] Sources(Read start) => start.Message.Message.Attrs["sources"] is Value.Text given
        ? [.. JsonElement.Parse(given.V).EnumerateArray().Select(s => (s.GetProperty("kind").GetString()!,
            s.TryGetProperty("from", out var from) ? from.GetString() : null, s.TryGetProperty("ref", out var at) ? at.GetString() : null))]
        : [];
}
