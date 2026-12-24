using System.Text.Json;
using Daoris.Kernel;
using Daoris.Records;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// What a task's writers did outlasts them (note 104). Whoever goes on is told what the record proves of each act, and nobody has to do one again to
// find out.
public sealed partial class BoardTests
{
    const string Mail = "plugin.mail.send";

    static ActId ActOf(string act) => new(1, 1, act);

    Task Intends(string session, string act, string input, string? door = Mail, Deed? does = null, params string[] files) =>
        runtime.SendAdmittedAsync(new SessionFact.ActIntended(session, ActOf(act), door is not null ? ActClass.Door : does is Deed.Edit ? ActClass.Write : ActClass.Run,
            door, input, Catch.Decided)
            { About = does is { } deed ? new(deed, input) : null, Files = files.Length == 0 ? null : [.. files.Select(f => new FileLocation(f))] }.ToMessage());

    Task Results(string session, string act, ActEnd end = ActEnd.Done, string said = "") =>
        runtime.SendAdmittedAsync(new SessionFact.ActEnded(session, ActOf(act), end, new(9, Entry.ActResult, said)).ToMessage());

    Task CutsOff(string session, string act, bool unstarted = false) =>
        runtime.SendAdmittedAsync(new SessionFact.CutOff(session, ActOf(act), new(9, Entry.CutOff, SessionFact.CutOff.Unknown)) { Unstarted = unstarted }.ToMessage());

    // The board names the doors it need not tell of, and the services that answer them name them again.
    [Fact]
    public void A_door_of_Daoris_s_own_leaves_no_act_on_the_task()
    {
        Assert.Equal(WorkProtocol.Doors.Order(), Team.Doors.Keys.Order());
        var board = new Board();
        var seq = 0L;
        BoardItem? On(Message message) => board.Take(new(++seq, null, clock.Now, message)).Task;
        On(new(WorkProtocol.Opened, "1") { Body = """{"repository":"lib","folder":"/work","branch":"line","title":"t","brief":"b","role":"r"}""" });
        On(new SessionFact.Requested("w", "r", new(), "/room", "b", null) { Task = "1", Lease = "room" }.ToMessage());
        foreach (var door in Team.Doors.Keys.Concat(Map.MapService.Doors.Keys).Append(RecordService.Name).Append(HandBackDoor))
            Assert.Null(On(new SessionFact.ActIntended("w", ActOf(door), ActClass.Door, door, "{}", Catch.Decided).ToMessage()));
        Assert.Single(On(new SessionFact.ActIntended("w", ActOf("mail"), ActClass.Door, Mail, "{}", Catch.Decided).ToMessage())!.Acts);
    }

    // What a start or a message says the record proves of an act: the heading its line stands under, or none where it is not told.
    static string? Proves(string text, string act)
    {
        var lines = text.Split('\n');
        var at = Array.FindIndex(lines, l => l.StartsWith("- ", StringComparison.Ordinal) && l.Contains(act, StringComparison.Ordinal));
        return at < 0 ? null : lines[..at].Last(l => l.Length > 0 && !l.StartsWith("- ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Each_writer_that_takes_over_is_told_what_was_done_what_may_have_been_and_what_never_began_and_a_reader_only_what_came_back()
    {
        await Leading("w1");
        await Intends("w1", "1", "the list");
        await Results("w1", "1", said: "Sent to 40 people.");
        await Intends("w1", "2", "the board");
        await Results("w1", "2", ActEnd.Failed, "Two of five addresses bounced.");
        await Intends("w1", "3", "the mayor");
        await CutsOff("w1", "3", unstarted: true);
        await Intends("w1", "4", "publish the page", door: null, does: Deed.Run);
        await CutsOff("w1", "4");
        // The service it was asked of is gone too, so nothing has said yet what became of it.
        await Intends("w1", "5", "the press");
        // Neither what the next writer sees in its own folder nor what changed nothing is worth its attention.
        await Intends("w1", "6", "notice.md", door: null, does: Deed.Edit, "notice.md");
        await Results("w1", "6");
        await Intends("w1", "7", "old notices", door: null, does: Deed.Search);
        await Results("w1", "7");

        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());
        var second = await Begin(await Take(runtime, Start), "w2");

        var (done, failed, never, unknown) = (Proves(second, "the list"), Proves(second, "the board"), Proves(second, "the mayor"), Proves(second, "publish the page"));
        Assert.Equal(4, new[] { done, failed, never, unknown }.OfType<string>().Distinct().Count());
        // That it was meant to happen proves neither that it did nor that it did not.
        Assert.Equal(unknown, Proves(second, "the press"));
        Assert.Contains("unknown", unknown);
        Assert.Contains("Sent to 40 people.", second);
        Assert.Contains("Two of five addresses bounced.", second);
        foreach (var quiet in (string[])["notice.md", "old notices"]) Assert.Null(Proves(second, quiet));

        // The next loss forgets nothing of the first writer and adds what the second did.
        await Intends("w2", "1", "the school");
        await Results("w2", "1", said: "Sent.");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Failed: LeaseEnded).ToMessage());
        var third = await Begin(await Take(runtime, Start), "w3");
        foreach (var kept in (string[])["the list", "the school"]) Assert.Equal(done, Proves(third, kept));
        foreach (var open in (string[])["publish the page", "the press"]) Assert.Equal(unknown, Proves(third, open));

        // A reader judges the result, not how it came to be. What a tool gave back is evidence for it; what a writer ran or meant to do is not.
        var reading = await Drafted("w3", Notice, "r1");
        foreach (var said in (string[])["Sent to 40 people.", "Two of five addresses bounced."]) Assert.Equal(1, Times(reading, said));
        foreach (var act in (string[])["the mayor", "the press", "publish the page", "notice.md"]) Assert.DoesNotContain(act, reading);
    }

    // An agent asked or started by a session, and its words back, as the runtime records them.
    async Task Asks(string session, string act, string child, string? role, string text, string said)
    {
        await Intends(session, act, JsonSerializer.Serialize(role is null ? new { brief = text } : (object)new { role, text }), role is null ? HelperDoor : AskDoor);
        await runtime.SendAdmittedAsync(new SessionFact.Requested(child, role ?? "writer", new(), "/agent-home/copies/room", text, null, new(session, ActOf(act)))
            { Colleague = role is not null }.ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed(child, said).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.ActEnded(session, ActOf(act), ActEnd.Done,
            new(9, Entry.Answer, $"{(role is null ? "Helper" : "Answer to")} {child}\n{said}")).ToMessage());
    }

    // The incident (note 121): a notice took its time from a tool and its badge from a colleague. Its reader was given neither, so it could only say
    // that both were written down. Whoever goes on, and whoever checks, has what each one gave, under its own name.
    [Fact]
    public async Task What_colleagues_helpers_and_tools_gave_reaches_the_next_writer_and_the_reader_under_their_names_and_no_writer_s_own_account_does()
    {
        const string Badge = "白鹭组戴什么标识？", Green = "松绿色袖章。", Time = "本次集合是早上 07:35。", Ferry = "末班渡船几点？", Last = "21:10。",
            Private = "照我的想法写得热闹些。", Count = "名单共 12 人。", Account = "交班：时间和标识都核实过了，照写即可。";
        await Leading("w1");
        await Asks("w1", "1", "s1", "station", Badge, Green);
        await runtime.SendAdmittedAsync(new SessionFact.ActIntended("w1", ActOf("2"), ActClass.Other, null, "{}", Catch.Decided)
            { About = new(Deed.Other) { Tool = "tide/time", Service = true } }.ToMessage());
        await Results("w1", "2", said: Time);
        // Punctuation in a built-in operation's name cannot turn it into outside evidence.
        await runtime.SendAdmittedAsync(new SessionFact.ActIntended("w1", ActOf("3"), ActClass.Other, null, "{}", Catch.Decided)
            { About = new(Deed.Other) { Tool = "local/plan" } }.ToMessage());
        await Results("w1", "3", said: Private);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());
        var next = await Begin(await Take(runtime, Start), "w2");

        // One already there is asked, and answers in a fact of its own.
        await Intends("w2", "1", JsonSerializer.Serialize(new { session = "77", text = Ferry }), AskDoor);
        await runtime.SendAdmittedAsync(new SessionFact.ActEnded("w2", ActOf("1"), ActEnd.Done, new(9, Entry.ActResult, "5"), 5).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Answered("w2", 5, WorkAnswer, new(10, Entry.Answer, $"Answer to 5\n{Last}")).ToMessage());
        await Asks("w2", "2", "h1", null, Private, Count);
        // Asked again, the same answer is the same evidence.
        await Asks("w2", "3", "s2", "station", Badge, Green);
        await runtime.SendAdmittedAsync(new SessionFact.Entered("w2", new(11, Entry.Thought, Private)).ToMessage());
        await Intends("w2", "4", JsonSerializer.Serialize(new { text = Account }), HandOverDoor);
        await Results("w2", "4", said: "Handover requested.");
        var reading = await Drafted("w2", Notice, "r1");

        Assert.Contains($"[session:w1, to station (session:s1)]\n{Badge}\n\n[station (session:s1)]\n{Green}", next);
        Assert.Contains("tide/time", next);
        foreach (var (words, by) in new[] { (Green, "station (session:s2)"), (Time, "tide/time, called by session:w1"), (Last, "session:77"),
            (Count, "session:h1, a helper session:w2 started") })
            Assert.Contains($"[{by}]\n{words}", reading);
        foreach (var words in new[] { Badge, Green, Time, Ferry, Last, Count }) Assert.Equal(1, Times(reading, words));
        Assert.Equal(1, Times(next, Time));
        foreach (var kept in new[] { Private, Account, "Handover requested." }) Assert.DoesNotContain(kept, reading);
        // It stands apart from the request, before the result it is evidence for.
        Assert.True(reading.IndexOf(Words, StringComparison.Ordinal) < reading.IndexOf(Green, StringComparison.Ordinal)
            && reading.IndexOf(Count, StringComparison.Ordinal) < reading.IndexOf("Result:", StringComparison.Ordinal));
    }

    // Nobody can go on from "the rest is somewhere in that session". The start names the one entry, and beside its words lets it be opened (note 177).
    [Fact]
    public async Task An_answer_too_long_for_a_start_names_the_entry_that_holds_all_of_it()
    {
        await Leading("w1");
        await runtime.SendAdmittedAsync(new SessionFact.ActIntended("w1", ActOf("1"), ActClass.Other, null, "{}", Catch.Decided)
            { About = new(Deed.Other) { Tool = "tide/table", Service = true } }.ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.ActEnded("w1", ActOf("1"), ActEnd.Done, new(9, Entry.ActResult, new string('t', 5000))).ToMessage());
        // Going back to a source is no evidence of its own.
        await Intends("w1", "2", """{"source":"9"}""", SourceDoor);
        await Results("w1", "2", said: "1\tread again");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());
        var start = await Take(runtime, Start);
        var message = start.Message.Message;
        Assert.Contains($"{new string('t', 4000)}\n[cut: the rest is in session:w1/9]", message.Body);
        Assert.DoesNotContain("read again", message.Body);
        var sources = JsonSerializer.Deserialize<Source[]>(((Value.Text)message.Attrs["sources"]!).V, JsonSerializerOptions.Web)!;
        Assert.Equal("session:w1/9", Assert.Single(sources, s => s.Original is not null).Original);
    }

    // Which version was looked at decides what an answer is worth, and what came back as a file is part of the answer (note 180).
    [Fact]
    public async Task What_went_with_a_question_and_the_files_that_came_back_reach_the_next_writer_and_the_reader()
    {
        const string Ask = "这一版坐得下吗？", Fits = "坐得下，表在这里。", Late = "以新表为准。";
        KeptFile made = new("核对.csv", "results/s1/7/核对.csv", 9), noted = new("批注.docx", "results/77/8/批注.docx", 9);
        NamedFile second = new(Sheet.Name, 2, "") { File = NewSheet, From = Person }, first = new(Sheet.Name, 1, "") { File = Sheet };
        await Leading("w1");
        await Intends("w1", "1", JsonSerializer.Serialize(new { role = "station", text = Ask, materials = new[] { Sheet.Name } }), AskDoor);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("s1", "station", new("pier"), "/agent-home/copies/room", Ask + second.Written(), null, new("w1", ActOf("1")))
            { Colleague = true, Files = [NewSheet] }.ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("s1", Fits) { Files = [made] }.ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.ActEnded("w1", ActOf("1"), ActEnd.Done, new(9, Entry.Answer, $"Answer to s1\n{Fits}") { Files = [made] }).ToMessage());
        // One already there takes it, and answers in a fact of its own. There the same file is version 4.
        await Intends("w1", "2", JsonSerializer.Serialize(new { session = "77", text = Ask, materials = new[] { first.Label } }), AskDoor);
        await runtime.SendAdmittedAsync(new SessionFact.ActEnded("w1", ActOf("2"), ActEnd.Done, new(10, Entry.ActResult, "5"), 5) { With = [first with { Revision = 4, Known = 1 }] }.ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Answered("w1", 5, WorkAnswer, new(11, Entry.Answer, $"Answer to 5\n{Late}") { Files = [noted] }).ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());

        var next = await Take(runtime, Start);
        var told = await Begin(next, "w2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice).ToMessage());
        var read = await Room("r1", reader: true);
        foreach (var (words, going) in new[] { (told, Going(next.Message.Message)), (await Begin(read, "r1", reader: true), Going(read.Message.Message)) })
        {
            Assert.Contains($"[session:w1, to station (session:s1)]\n{Ask}\n\n[Given with it. Open them at these paths.]\n- {Sheet.Name}, version 2: {NewSheet.Place}\n", words);
            Assert.Contains($"- {Sheet.Name}, version 1 (version 4 to the one asked): {Sheet.Place}\n\n[session:77]\n{Late}\n\n[Files handed back with it. Open them at these paths.]\n- 批注.docx: {noted.Place}", words);
            Assert.Contains($"{Fits}\n\n[Files handed back with it. Open them at these paths.]\n- 核对.csv: {made.Place}", words);
            Assert.Equal(new[] { Sheet, NewSheet, made, noted }.Select(f => f.Path).Order(), going.Order());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_result_that_comes_after_its_writer_is_gone_reaches_the_one_at_work_once(bool down)
    {
        var task = await Leading("w1");
        await Intends("w1", "1", "the list");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());
        var start = await Begin(await Take(runtime, Start), "w2");
        await Becomes(task, "working");
        var unknown = Proves(start, "the list");
        Assert.NotNull(unknown);

        if (down) await Detach();
        await Results("w1", "1", said: "Sent to 40 people.");
        if (down) await StartWork(bus.Attach(work.Consumer));

        var told = await Take(runtime, Say);
        var message = told.Message.Message;
        Assert.Equal("w2", message.Subject);
        // It must not wait for the turn to end: the act may be done again in it.
        Assert.Null(message.Attrs["delivery"]);
        Assert.NotEqual(unknown, Proves(message.Body, "the list"));
        Assert.Contains("Sent to 40 people.", message.Body);
        await Receive(told);
        await Restart();
        // Its own acts are its own to know.
        await Intends("w2", "1", "the school");
        await Results("w2", "1");
        await Open();
        Assert.Equal(1, Sent(Say));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lead_is_told_what_a_part_did_only_where_the_part_brought_no_answer_to_say_so(bool answered)
    {
        var (_, parts) = await Delegated(1);
        await Intends("d1", "1", "the ferry");
        await Results("d1", "1", said: "Booked.");
        await PartBack("d1", answered ? "17:45 蓝鲸厅集合。" : null, answered ? null : "The provider went away.");

        var told = await Take(runtime, Say);
        var message = told.Message.Message;
        await Receive(told);
        Assert.Equal("lead", message.Subject);
        Assert.Equal(answered, Proves(message.Body, "the ferry") is null);
        if (!answered) Assert.Contains($"for task {parts[0]}", message.Body);
        // The lead's next writer goes on from the same account.
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", Failed: LeaseEnded).ToMessage());
        Assert.Equal(answered, Proves(await Begin(await Take(runtime, Start), "lead2"), "the ferry") is null);
    }

    [Fact]
    public async Task A_project_writer_that_takes_over_is_told_and_the_check_of_its_submission_is_not()
    {
        var (task, first) = await Staffed("one");
        await Intends(first, "1", "the list");
        await Results(first, "1");
        await Intends(first, "2", "git push origin next", door: null, does: Deed.Run);
        await CutsOff(first, "2");
        var next = await Lost(task, first, "one");
        var brief = store.Get(store.Broadcasts(0, long.MaxValue).Last(m => m.Kind == Start).Seq)!.Message.Body;
        var (done, unknown) = (Proves(brief, "the list"), Proves(brief, "git push"));
        Assert.NotNull(done);
        Assert.NotNull(unknown);
        Assert.NotEqual(done, unknown);

        await runtime.SendAdmittedAsync(new SessionFact.Closed(next, "Added average.").ToMessage());
        var proof = await Accept(task);
        foreach (var act in (string[])["the list", "git push"]) Assert.DoesNotContain(act, proof.Body);
    }

    [Fact]
    public async Task A_long_history_of_commands_is_cut_short_and_what_a_door_did_is_not_lost_in_it()
    {
        await Leading("w1");
        await Intends("w1", "mail", "the list");
        await Results("w1", "mail");
        const int Runs = 60;
        for (var i = 0; i < Runs; i++)
        {
            await Intends("w1", $"run-{i}", $"step {i}. {new string('x', 150)}", door: null, does: Deed.Run);
            await Results("w1", $"run-{i}");
        }
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Failed: LeaseEnded).ToMessage());
        var start = await Begin(await Take(runtime, Start), "w2");
        Assert.NotNull(Proves(start, "the list"));
        Assert.NotNull(Proves(start, $"step {Runs - 1}."));
        Assert.Null(Proves(start, "step 0."));
        Assert.Contains("left out", start);
    }
}
