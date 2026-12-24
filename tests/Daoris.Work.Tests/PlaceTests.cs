using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

/// <summary>A project with no repository has a board, waits and looks back as one with a repository does (note 209).</summary>
public sealed partial class BoardTests
{
    async Task<string[]> Listed(object place, Handle? from = null, bool refused = false)
    {
        var answer = await Ask("board", place, from: from, refused: refused);
        return refused ? [] : [.. answer.EnumerateArray().Select(t => t.GetProperty("id").GetString()!)];
    }

    [Fact]
    public async Task A_project_with_no_repository_lists_its_own_work_and_a_session_there_reads_no_other_place()
    {
        await RegisterSite();
        var lake = await Leading("w1", "lake");
        var camp = await Leading("w2", "camp");
        var loose = await Leading("w3");
        var repository = await Open();
        Assert.Equal([lake], await Listed(new { workspace = "lake" }));
        Assert.Equal([camp], await Listed(new { workspace = "camp" }));
        Assert.Equal([loose, camp, lake], await Listed(new { }));
        Assert.Equal([repository], await Listed(new { repository = "lib" }));
        await Listed(new { room = "竞选" }, refused: true);

        await using var agent = await Plain("w1", "lake");
        Assert.Equal([lake], await Listed(new { }, agent));
        Assert.Equal([lake], await Listed(new { workspace = "lake" }, agent));
        await Listed(new { workspace = "camp" }, agent, refused: true);
        await Listed(new { repository = "lib" }, agent, refused: true);
    }

    [Fact]
    public async Task Plain_work_waits_for_another_request_of_its_workspace_and_goes_on_with_what_it_brought()
    {
        async Task<string> At(string workspace, string session, string room)
        {
            var task = await OpenWork(workspace);
            await Begin(await Room(room), session, room: room);
            return task;
        }
        var schedule = await At("lake", "w1", "dates");
        var notice = await At("lake", "w2", "words");
        var elsewhere = await At("camp", "w3", "tent");
        await using var writer = await Plain("w2", "lake");
        await Ask("wait", new { tasks = new[] { elsewhere } }, from: writer, refused: true);
        await Ask("wait", new { tasks = new[] { schedule } }, from: writer);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", "等日程定下来。").ToMessage());
        await Becomes(notice, "waiting");

        await Drafted("w1", Hours, "r1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack("dates");
        // It goes on in the room it kept, with the answer.
        Assert.Contains(Hours, await Begin(await Take(runtime, Start), "w4", room: "words"));
        Assert.Equal("done", await Status(schedule));
    }

    // Looking back needs the record and a place to put what it learned, and neither is a repository.
    [Fact]
    public async Task A_retrospective_of_plain_work_reads_its_record_and_hands_the_lesson_to_a_writer_there()
    {
        const string Proposal = "以后每份通知都先写集合时间。";
        var task = await Leading("w1", "lake");
        await Drafted("w1", Notice, "r1");
        await Ask("retrospective", new { task, title = "回看", role = "writer" }, refused: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await RoomBack("r1");
        await RoomBack("room");
        await Becomes(task, "done");
        var replay = Replayed();
        Assert.Contains("retrospective", replay.Actions(replay[task]));

        await Ask("retrospective", new { task, repository = "lib", title = "回看", role = "writer" }, refused: true);
        var review = Id(await Ask("retrospective", new { task, title = "回看", role = "writer" }));
        var start = await Room("look");
        var m = start.Message.Message;
        Assert.Equal((Value.Of("true"), Value.Of("lake")), (m.Attrs["readOnly"], m.Attrs["workspace"]));
        Assert.Null(m.Attrs["repository"]);
        Assert.Equal(["record", "status"], ((Value.Texts)m.Attrs["readerDoors"]!).V.ToArray());
        Assert.DoesNotContain("repository", m.Body);
        await runtime.SendAdmittedAsync(new SessionFact.Requested("looker", "writer", new("lake"), "/agent-home/copies/look", m.Body, null)
            { Lease = "look", ReadOnly = true, Task = review }.ToMessage());
        await Answer(runtime, start, new(Started, "looker") { Attrs = Attrs.None.With("session", "looker") });
        await Reads("looker", new { task }, """{"entries":[]}""");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("looker", Proposal).ToMessage());
        await RoomBack("look");
        var next = await Room("next");
        Assert.Contains(Proposal, next.Message.Message.Body);
        Assert.Contains("learn", next.Message.Message.Body);
        Assert.Null(next.Message.Message.Attrs["readOnly"]);
        Assert.Equal(Value.Of("lake"), next.Message.Message.Attrs["workspace"]);
    }

    [Fact]
    public async Task A_span_of_a_workspace_without_a_repository_can_be_looked_back_on()
    {
        var span = new { workspace = "lake", title = "这一周", role = "writer", from = clock.Now.AddDays(-7), until = clock.Now };
        await using var visitor = await Plain("w9", "camp");
        await Ask("retrospective", span, from: visitor, refused: true);
        await Ask("retrospective", new { span.workspace, span.title, span.role, span.from, span.until, folder = "/work" }, refused: true);
        var opened = await Ask("retrospective", span);
        var source = opened.GetProperty("retrospective");
        Assert.Equal("lake", source.GetProperty("workspace").GetString());
        Assert.Equal("", opened.GetProperty("folder").GetString());
        await Room("look");
    }

    Board Replayed()
    {
        var replay = new Board();
        foreach (var row in store.Broadcasts(0, long.MaxValue).Where(r => Board.Watched.Contains(r.Kind))) TaskHistory.Apply(replay, store.Get(row.Seq)!);
        return replay;
    }

    // One finished call of record, as Runtime puts it on the session's record.
    async Task Reads(string session, object query, string answer)
    {
        await Intends(session, "look", JsonSerializer.Serialize(query), Records.RecordService.Name);
        await runtime.SendAdmittedAsync(new SessionFact.ActEnded(session, ActOf("look"), ActEnd.Done, new(1, Entry.Answer, answer)).ToMessage());
    }
}
