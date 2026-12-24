using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// What the person says to one agent, with no task to keep it, is found by the next one: whose words, where and when they were said, what they
// answered, and what the person changed afterwards.
public sealed partial class BoardTests
{
    Task Opens(string session, Place place, string brief, string folder = "/desk/own", bool own = true) =>
        Fact(new SessionFact.Requested(session, "writer", place, folder, brief, null) { From = Person, Own = own });

    static JsonElement[] Entries(JsonElement page) => [.. page.GetProperty("entries").EnumerateArray()];

    static string? Field(JsonElement entry, string name) => entry.TryGetProperty(name, out var value) ? value.GetString() : null;

    // The words an entry brings, and how they stand.
    static (string?, string?) Stands(JsonElement entry) =>
        (entry.TryGetProperty("note", out var note) && note.ValueKind == JsonValueKind.Object ? Field(note, "text") : Field(entry, "brief"), Field(entry, "state"));

    [Fact]
    public async Task What_the_person_said_in_a_conversation_is_found_by_a_word_and_read_on_to_what_changed_it()
    {
        const string Asked = "周日带孩子去看水鸟，先聊聊怎么安排。", Offer = "北岸近，南岸鸟多。去哪一岸？", First = "北岸吧，七点半集合。",
            Later = "风大，改到另一边，时间不变。", Rule = "观鸟都不带无人机。";
        await StartRecords();
        await Opens("talk", new("lake"), Asked);
        await WaitsOnPerson("talk", 3, Offer);
        await PersonSays("talk", 4, First);
        await Fact(new SessionFact.TurnStarted("talk", 1, 2, 4));
        await Fact(new SessionFact.Entered("talk", new(5, Entry.Said, "好，记下了。")));
        await PersonSays("talk", 6, Later);
        await using (var talk = await Talker(Events)) await Ask("learn", new { audience = "project", text = Rule, why = "The person settled it." }, from: talk);
        // A place of the same request elsewhere, a repository of the workspace's name, and the words Work itself brings.
        await Opens("valley", new("valley"), Asked);
        await PersonSays("valley", 4, "北岸吧，九点集合。");
        await Opens("site", new("lake", "lib"), "北岸的页面改一下。");
        await Fact(new SessionFact.Entered("talk", new(7, Entry.Message, "北岸 from a part", From: "service:work")));

        // Another maker's agent, in another conversation there, has one word to go by.
        await using var next = await Placed("next", Scope.Workspace("lake").Name);
        var found = Assert.Single(Entries(await Ask("record", new { about = "北岸 集合" }, from: next)));
        Assert.Equal((First, "said"), Stands(found));
        Assert.Equal(("talk", Person, "lake", ""), (Field(found, "session"), Field(found, "author"), Field(found, "workspace"), Field(found, "task")));
        var note = found.GetProperty("note");
        Assert.Equal((Offer, "desktop"), (Field(note.GetProperty("answers"), "text"), Field(note, "seat")));

        // The change says none of the words it was found by. The conversation holds it, before what it changed.
        var course = Entries(await Ask("record", new { session = Field(found, "session") }, from: next));
        Assert.Equal([("", "inForce"), (Later, "said"), (First, "said"), (Asked, "said")], course.Select(e => e.TryGetProperty("lesson", out _) ? ("", Field(e, "state")) : Stands(e)));
        Assert.Equal(Rule, Field(course[0].GetProperty("lesson"), "text"));

        // No other place can be read into, whatever the conversation is called.
        Assert.Empty(Entries(await Ask("record", new { session = "valley" }, from: next)));
        await Ask("record", new { workspace = "valley", session = "valley" }, from: next, refused: true);
        await using var elsewhere = await Placed("far", Scope.Workspace("valley").Name);
        Assert.Equal("北岸吧，九点集合。", Stands(Assert.Single(Entries(await Ask("record", new { about = "北岸 集合" }, from: elsewhere)))).Item1);
        await using var site = await Placed("near", [.. new Place("lake", "lib").Names]);
        Assert.Equal(["site"], Entries(await Ask("record", new { about = "北岸" }, from: site)).Select(e => Field(e, "session")));
    }

    [Fact]
    public async Task Words_the_person_changed_took_back_or_said_another_way_tell_so_wherever_they_are_found()
    {
        const string Here = "/desk/a/园地", There = "/desk/b/园地";
        var task = Id(await Ask("open", new { title = "观察卡", brief = Words, role = "writer" }, seat: "desktop"));
        await Opens("talk", new(), "聊聊周日。", Here, own: false);
        await Fact(new SessionFact.Entered("talk", new(2, Entry.Brief, "聊聊周日。") { Files = [Sheet] }));
        await WaitsOnPerson("talk", 3, "哪一岸？");
        await Fact(new SessionFact.Entered("talk", new(4, Entry.Message, "北岸集合。", From: Person) { Seat = "desktop", Files = [Sheet] }));
        await Fact(new SessionFact.Revised("talk", 4, "南岸集合。"));
        await PersonSays("talk", 5, "带上无人机集合。");
        await Fact(new SessionFact.Unsaid("talk", 5));
        await PersonSays("talk", 6, "七点半集合。");
        await Fact(new SessionFact.Requested("again", "writer", new(), Here, "八点集合。", null) { From = Person, Origin = new("talk", 5, 6) });
        await Fact(new SessionFact.Branched("again", [new(2, 2, default)]));
        await Fact(new SessionFact.Entered("again", new(3, Entry.Message, "八点集合。", From: Person)));
        // Gone on with somebody from there, in a conversation of its own: what is said is that one's alone, though the way back is known.
        await Fact(new SessionFact.Requested("alone", "writer", new(), "/desk/own", "陪我聊聊。", null) { From = Person, Own = true, Origin = new("talk", 6) { Alone = true } });
        await Intends("talk", "a", """{"brief":"Look up the birds."}""", HelperDoor);
        await Fact(new SessionFact.Requested("helper", "writer", new(), Here, "Look up the birds.", null, new("talk", ActOf("a"))) { From = "session:talk" });
        await PersonSays("helper", 3, "集合时用中文鸟名。");
        await Opens("other", new(), "南岸集合。", There, own: false);
        await StartRecords();

        await using var next = await Plain("next");
        var found = Entries(await Ask("record", new { about = "集合" }, from: next));
        Assert.Equal([("南岸集合。", "said", There), ("集合时用中文鸟名。", "said", Here), ("八点集合。", "said", Here), ("七点半集合。", "reworded", Here),
            ("带上无人机集合。", "withdrawn", Here), ("南岸集合。", "said", Here), ("北岸集合。", "replaced", Here)],
            found.Select(e => (Stands(e).Item1, Stands(e).Item2, Field(e, "folder"))));
        string Seq(int at) => found[at].GetProperty("seq").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal([null, null, null, Seq(2), null, null, Seq(5)], found.Select(e => Field(e, "endedBy")));
        // A change of the words keeps what they answered and the file that came with them.
        foreach (var at in new[] { 5, 6 })
            Assert.Equal(("哪一岸？", Sheet.Name), (Field(found[at].GetProperty("note").GetProperty("answers"), "text"),
                Field(found[at].GetProperty("note").GetProperty("materials").EnumerateArray().Single(), "name")));

        // One conversation reads whole: whoever helps there, and the way out of it, but not the other folder of its name or the task beside it.
        Assert.Equal(["helper", "again", "talk", "talk", "talk", "talk", "talk"],
            Entries(await Ask("record", new { session = "talk" }, from: next)).Select(e => Field(e, "session")));
        // A reader checks a result by what the person said as well.
        var child = await runtime.SendAdmittedAsync(ConfigurationService.OpenConsumer("reader", Attrs.None.With("session", "r1").With("place", Value.List([])).With("reads", task)));
        await using var reader = bus.Attach(child.Made!.Value);
        Assert.Equal(7, Entries(await Ask("record", new { about = "集合" }, from: reader)).Length);
    }

    // A message that waits for a task's writer can still be changed or taken back, and so it can once that writer has been stopped. Whoever comes next, the
    // reader and the board go by what the person left there, with its files, and the record tells what became of the first words.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Words_changed_or_taken_back_while_they_waited_for_a_writer_stand_on_its_task_as_the_person_left_them(bool stopped)
    {
        const string Question = "哪一岸？", Hasty = "先带无人机集合。", First = "北岸集合。", Meant = "南岸集合。", Extra = "再按航线集合。";
        KeptFile sheet = Sheet with { Path = "attachments/3/表.xlsx" }, route = new("航线.pdf", "attachments/3/航线.pdf", 7);
        Task Says(int entry, string text, params KeptFile[] files) =>
            Fact(new SessionFact.Entered("w1", new(entry, Entry.Message, text, From: Person) { Seat = "desktop", Files = files.Length == 0 ? null : files }));
        await StartRecords();
        var task = await OpenWithSheet();
        await Begin(await Room(), "w1");
        await Holds(task, "w1");
        await WaitsOnPerson("w1", 3, Question);
        await Says(4, Hasty);
        await Fact(new SessionFact.Unsaid("w1", 4));
        await Says(5, First, NewSheet);
        await Says(6, Extra, sheet, route);
        if (stopped)
        {
            await Ask("pause", new { task }, seat: "desktop");
            await Command(Stop, "w1");
            await Fact(new SessionFact.Became("w1", SessionState.Stopped));
            while (Held(await Ask("status", new { task })).Item2 is not null) await Task.Yield();
        }
        await Fact(new SessionFact.Revised("w1", 5, Meant));
        await Fact(new SessionFact.Unsaid("w1", 6));
        await Restart();

        var now = await Ask("status", new { task });
        Assert.Equal([Meant], now.GetProperty("notes").EnumerateArray().Where(n => Field(n, "author") == Person && Field(n, "action") is null).Select(n => Field(n, "text")));
        Assert.Equal([(Sheet.Name, 2, NewSheet.Path)], now.GetProperty("materials").EnumerateArray()
            .Select(m => (Field(m, "name")!, m.GetProperty("revision").GetInt32(), Field(m.GetProperty("file"), "path")!)));
        // What was never said to anyone is no word of the person's to quote.
        await using (var writer = await Plain("w1"))
            if (!stopped) Assert.False((await Ask("learn", new { task, audience = "project", text = Hasty, why = "y" }, from: writer)).GetProperty("personSaid").GetBoolean());

        if (stopped) await Ask("resume", new { task }, seat: "desktop");
        else await Fact(new SessionFact.Closed("w1", Notice));
        var next = stopped ? await Take(runtime, Start) : await Room("r1", reader: true);
        Assert.Equal([NewSheet.Path], Going(next.Message.Message));
        var given = next.Message.Message.Body;
        Assert.Contains($"{Of(Question, "session:w1, to the person")}{Of($"{Meant}\n[New versions given: {Sheet.Name}]")}", given);
        foreach (var gone in (string[])[Hasty, First, Extra, route.Name]) Assert.DoesNotContain(gone, given);

        await using var reads = await Plain("later");
        var found = Entries(await Ask("record", new { task, kind = "notes", about = "集合" }, from: reads));
        Assert.Equal([Meant, Extra, First, Hasty], found.Select(e => Stands(e).Item1));
        Assert.Equal(["withdrawn", "replaced", "withdrawn"], found[1..].Select(e => Field(e, "state")));
        Assert.Equal([null, null, found[0].GetProperty("seq").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture), null], found.Select(e => Field(e, "endedBy")));
        Assert.DoesNotContain(Entries(await Ask("record", new { task }, from: reads)), e => Field(e, "kind") == Unsaid);
    }

    // A part serves its lead's request as it stood when it was handed out. What the person had not finished saying then is no part of it.
    [Fact]
    public async Task A_part_that_starts_later_serves_the_words_the_person_left_on_its_lead()
    {
        const string First = "Meet on the north bank.", Meant = "Meet on the south bank.", Gone = "Bring the drone.";
        var (_, holder) = await Staffed("parent");
        var line = $"daoris/{branches.Single()}";
        await PersonSays(holder, 4, First);
        await PersonSays(holder, 5, Gone);
        await using var writer = await Agent(holder);
        await Ask("split", new { children = Parts, ordered = true }, from: writer);
        await OnLine(line, "a");
        await Fact(new SessionFact.Revised(holder, 4, Meant));
        Assert.Contains(Of(Meant), await Told("a"));
        await Fact(new SessionFact.Unsaid(holder, 5));
        Assert.Contains("[The person took this back]\n" + Gone, await Told("a"));
        await Fact(new SessionFact.Closed("a", "Counted."));
        await AcceptReturn(await Take(copies, CopiesService.Return), "a");
        var next = Assert.Single(await OnLine(line, "b"));
        Assert.Contains(Of(Meant), next);
        Assert.DoesNotContain(First, next);
        Assert.DoesNotContain(Gone, next);
    }

    [Fact]
    public async Task A_conversation_hands_on_and_quotes_what_the_person_left_there()
    {
        const string Gone = "都带无人机。", First = "北岸集合。", Meant = "南岸集合。";
        await Talking(files: [Sheet]);
        await Fact(new SessionFact.Entered("talk", new(4, Entry.Message, Gone, From: Person) { Files = [NewSheet] }));
        await PersonSays("talk", 5, First);
        await Fact(new SessionFact.Unsaid("talk", 4));
        await Fact(new SessionFact.Revised("talk", 5, Meant));
        await Restart();
        await using var talk = await Talker(Events);
        async Task<bool> Said(string text) => (await Ask("learn", new { audience = "project", text, why = "y" }, from: talk)).GetProperty("personSaid").GetBoolean();
        Assert.Equal((false, false, true), (await Said(Gone), await Said(First), await Said(Meant)));
        await Ask("split", new { children = new[] { new { title = "活动安排", brief = "几点集合？", role = "events", workspace = "camp", materials = new[] { Sheet.Name } } } }, from: talk);
        Assert.Equal([Sheet.Path], Going((await Delegate("d1")).Start));
    }
}
