using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// A file that is no text goes through the work as the file itself: every start and every message that names it carries it along, so whoever is told of it
// has it (note 103).
public sealed partial class BoardTests
{
    static readonly KeptFile Sheet = new("表.xlsx", "attachments/1/表.xlsx", 9), NewSheet = Sheet with { Path = "attachments/2/表.xlsx" };
    static readonly object[] Sheets = [new { name = Sheet.Name }];

    static string[] Going(Message message) => [.. KeptFile.Of(message).Select(f => f.Path)];
    async Task<string> OpenWithSheet() =>
        Id(await Ask("open", new { title = "潮汐简讯", brief = Words, role = "writer", materials = Sheets }, seat: "desktop", file: Sheet));

    [Fact]
    public async Task A_file_goes_to_the_writer_and_the_part_it_is_named_to_and_a_new_version_reaches_both()
    {
        await Ask("open", new { brief = Words, materials = Sheets }, seat: "desktop", refused: true);
        var task = await OpenWithSheet();
        var start = await Room();
        Assert.Equal([Sheet.Path], Going(start.Message.Message));
        Assert.Contains($"[Material 表.xlsx, version 1, from person]\nOpen the file at {Sheet.Place}\n", await Begin(start, "lead"));
        await using var lead = await Lead("lead", Events, Rides);
        object Named(object part, string[] materials) => ReferenceEquals(part, Delegations[0])
            ? new { title = "活动安排", brief = "雨天场几点集合？", role = "events", workspace = "camp", materials }
            : new { title = "接驳安排", brief = "搭哪班车？", role = "rides", workspace = "valley", materials };
        var parts = (await Ask("split", new { task, children = new[] { Named(Delegations[0], [Sheet.Name]), Named(Delegations[1], []) } }, from: lead))
            .EnumerateArray().Select(Id).ToArray();
        var (brief, asked) = await Delegate("d1");
        Assert.Equal([Sheet.Path], Going(asked));
        Assert.Contains(Sheet.Place, brief);
        Assert.Empty(Going((await Delegate("d2")).Start));

        await Ask("redirect", new { task, text = Change, materials = Sheets }, seat: "desktop", file: NewSheet);
        var told = await Command(Say, "lead");
        Assert.Equal([NewSheet.Path], Going(told));
        Assert.Contains($"[Material 表.xlsx, version 2, from person]\nOpen the file at {NewSheet.Place}\n", told.Body);
        // The words the lead was given say where it is, so that names it as well as its own name does.
        await Ask("redirect", new { task = parts[0], text = "按新表再核。", materials = new[] { new { name = NewSheet.Place } } }, from: lead);
        Assert.Equal([NewSheet.Path], Going(await Command(Say, "d1")));
        Assert.Equal(("表.xlsx", 2), (await Ask("status", new { task = parts[0] })).GetProperty("materials").EnumerateArray()
            .Select(m => (m.GetProperty("name").GetString()!, m.GetProperty("revision").GetInt32())).Single());
    }

    [Fact]
    public async Task A_file_the_person_gives_the_writer_in_its_conversation_is_the_requests_new_version_across_a_restart()
    {
        var task = await OpenWithSheet();
        await Begin(await Room(), "w1");
        while (Held(await Ask("status", new { task })).Item2 != "w1") await Task.Yield();
        await runtime.SendAdmittedAsync(new SessionFact.Entered("w1", new(3, Entry.Message, "用这一版", From: Person) { Seat = "desktop", Files = [NewSheet] }).ToMessage());
        await Restart();
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Notice).ToMessage());
        var read = await Room("r1", reader: true);
        Assert.Equal([NewSheet.Path], Going(read.Message.Message));
        var words = await Begin(read, "r1", reader: true);
        Assert.Contains($"Open the file at {NewSheet.Place}", words);
        Assert.DoesNotContain(Sheet.Place, words);
    }

    [Fact]
    public async Task What_a_writer_hands_back_goes_to_its_reader_and_the_next_writer_and_what_a_part_gives_back_to_its_lead()
    {
        var draft = new KeptFile("成果/告示.docx", "results/d1/7/成果/告示.docx", 5);
        await Delegated(1);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("d1", "写好了。") { Files = [draft] }.ToMessage());
        await RoomBack("d1");
        var reply = await Take(runtime, Say);
        Assert.Equal("lead", reply.Message.Message.Subject);
        Assert.Equal([draft.Path], Going(reply.Message.Message));
        Assert.Contains($"- 成果/告示.docx: {draft.Place}", reply.Message.Message.Body);
        await Receive(reply);
        await runtime.SendAdmittedAsync(new SessionFact.Taken("lead", 5).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", Notice) { Files = [draft with { Path = "results/lead/9/成果/告示.docx" }] }.ToMessage());
        var read = await Room("r1", reader: true);
        Assert.Contains("results/lead/9/成果/告示.docx", Going(read.Message.Message));
        Assert.Contains(".daoris/results/lead/9/成果/告示.docx", await Begin(read, "r1", reader: true));
    }

    // A file in an agent's folder can change or go the moment it is named, so it is kept first and only then handed on.
    [Fact]
    public async Task A_lead_hands_on_a_file_of_its_own_folder_once_it_is_kept_and_nothing_is_opened_where_it_cannot_be()
    {
        await runtime.DeclareAndJoinAsync("files", [Keep], 1, FakeClock.Lease, until: until);
        var task = await OpenWithSheet();
        await Begin(await Room(), "lead");
        await using var lead = await Lead("lead", Events);
        var count = Openings();
        Task<JsonElement> Split(bool refused) => Ask("split", new { task, children = new[]
            { new { title = "活动安排", brief = "按初稿核对。", role = "events", workspace = "camp", materials = new[] { "./out/初稿.docx", Sheet.Name } } } }, from: lead, refused: refused);

        var asked = Split(refused: true);
        var keep = await Take(runtime, Keep);
        Assert.Equal(("lead", "./out/初稿.docx"), (keep.Message.Message.Subject, JsonElement.Parse(keep.Message.Message.Body).EnumerateArray().Single().GetString()));
        await Answer(runtime, keep, new(Refused, "lead") { Text = "there is no out/初稿.docx in your folder." });
        Assert.Contains("there is no out/初稿.docx", (await asked).GetString());
        Assert.Equal(count, Openings());

        asked = Split(refused: false);
        keep = await Take(runtime, Keep);
        await Answer(runtime, keep, new(Done, "lead") { Body = KeptFile.Write([new("out/初稿.docx", "results/lead/8/out/初稿.docx", 5)])! });
        await asked;
        var (brief, start) = await Delegate("d1");
        Assert.Equal(["results/lead/8/out/初稿.docx", Sheet.Path], Going(start));
        Assert.Contains("[Material 初稿.docx, version 1", brief);
    }
}
