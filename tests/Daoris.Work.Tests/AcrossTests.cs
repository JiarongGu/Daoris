using System.Text.Json;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

/// <summary>Work that crosses repositories, people's words and writers (note 209): an answer that changes nothing still comes back, a check reads the
/// request as it now stands, and everyone who wrote a result is kept from reading it.</summary>
public sealed partial class BoardTests
{
    const string Looked = "窗口在 opening.md 里写着：雨天改到二楼。没有需要改的地方。";
    const string Also = "补充一句：雨天场改到二楼。";
    const string Fixes = """{"verdict":"fix","findings":"没有写雨天场改到二楼。"}""";

    Task Finish(string task, Message proof, string outcome, string? why = null) =>
        delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = outcome, Text = why });

    Task Pinned(string task, Message proof, object check) => delivery.SendAdmittedAsync(new("delivery.candidate@1", task) { Re = proof.Re,
        Body = JsonSerializer.Serialize(new { commit = "abc", tree = "tree", head = "tip", checks = new[] { check }, tries = 3 }) });

    static string Request(Message proof) => JsonElement.Parse(proof.Body).GetProperty("brief").GetString()!;

    // The incident: a lead asked another repository a question. The part answered it, had nothing to commit, and the lead was told only that
    // the part's branch had no commit.
    [Fact]
    public async Task A_part_that_answers_from_another_repository_without_changing_it_gives_its_lead_the_answer()
    {
        await RegisterSite();
        var task = await Open();
        await Claimed(task, "tree", "lead");
        var part = Id((await Ask("split", new { task, children = new[] { Site } }))[0]);
        await SiteBuilder("page", "b1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", "已请网站查看。").ToMessage());
        await runtime.SendAdmittedAsync(new SessionFact.Closed("b1", Looked).ToMessage());
        await Finish(part, await Accept(part), "unchanged", "line has no change of its own.");
        await Returned("page");
        var back = await Take(runtime, Start);
        Assert.Contains(Looked, back.Message.Message.Body);
        Assert.Equal("done", await Status(part));
    }

    [Fact]
    public async Task A_task_whose_repository_needed_no_change_ends_with_its_answer_and_one_without_words_waits()
    {
        var task = await Open();
        await Claimed(task, "tree", "w1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Looked).ToMessage());
        await Finish(task, await Accept(task), "unchanged");
        await Returned("tree");
        var done = await Ask("status", new { task });
        Assert.Equal(("done", Looked), (done.GetProperty("status").GetString(), done.GetProperty("draft").GetProperty("text").GetString()));

        var silent = await Open();
        await Claimed(silent, "tree2", "w2");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", "").ToMessage());
        await Finish(silent, await Accept(silent), "unchanged");
        await Becomes(silent, "ready");
    }

    // The incident: the person added a line while the result was being read. The reader never saw it and passed the result without it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Words_added_while_plain_work_is_read_start_its_reader_again_and_a_missing_one_goes_back_to_the_writer(bool restart)
    {
        var task = await Leading("w1");
        await Drafted("w1", Notice, "r1");
        await Ask("note", new { task, text = Also }, seat: "desktop");
        Read[] both = [await Take(runtime, Stop), await Take(copies, CopiesService.Take)];
        Assert.Equal("r1", both[0].Message.Message.Subject);
        // What the first reader said was about the request before.
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r1", Passing, Reader: Clean).ToMessage());
        await Answer(runtime, both[0], new(CarriedOut, "r1"));
        var named = JsonSerializer.Deserialize<CopyRequest>(both[1].Message.Message.Body, Wire)!.Task;
        await Answer(copies, both[1], new("copies.done@1", named)
            { Body = JsonSerializer.Serialize(new CopyLease("r2", "", named, "/agent-home/copies/r2", null, "", ""), Wire) });
        await RoomBack("r1");
        var reread = await Begin(await Take(runtime, Start), "r2", reader: true);
        Assert.Contains(Also, reread);
        Assert.Contains(Notice, reread);
        Assert.Equal("checking", await Status(task));
        if (restart) await Restart();

        await runtime.SendAdmittedAsync(new SessionFact.Closed("r2", Fixes, Reader: Clean).ToMessage());
        await RoomBack("r2");
        // Its writer never had those words, so it goes on with them and with what the reader found.
        var again = await Begin(await Take(runtime, Start), "w2");
        Assert.Contains(Also, again);
        Assert.Contains("没有写雨天场改到二楼", again);
        Assert.Contains(Notice, again);
        // The next one had them. What its reader sends back waits for the person, as ever.
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice + Also).ToMessage());
        await Begin(await Room("r3", reader: true), "r3", reader: true);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("r3", Fixes, Reader: Clean).ToMessage());
        await RoomBack("r3");
        await Becomes(task, "person");
        Assert.Equal(5, Starts());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Words_added_while_a_project_reads_a_change_have_it_read_again_with_them_and_no_new_writer(bool restart)
    {
        var task = await Open();
        await Claimed(task, "tree", "w1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Built).ToMessage());
        var first = await Accept(task);
        await Pinned(task, first, new { name = "design", role = "reviewer", minutes = 5 });
        await Ask("note", new { task, text = Also }, seat: "desktop");
        Assert.Contains(store.Broadcasts(0, long.MaxValue), m => m.Kind == "task.cancelled@1" && store.Get(m.Seq)!.Message.Re == first.Re);
        if (restart) await Restart();
        await Finish(task, first, "stopped");
        var second = await Accept(task);
        Assert.NotEqual(first.Re, second.Re);
        Assert.DoesNotContain(Also, Request(first));
        Assert.Contains(Also, Request(second));
        Assert.Equal(1, Starts());
        await Landed(task, second);
        await Returned("tree");
        Assert.Equal("done", await Status(task));
    }

    // Programs do not read the request, so words that change nothing they check leave them running.
    [Fact]
    public async Task Words_added_while_only_programs_check_a_change_leave_the_check_as_it_is()
    {
        var task = await Open();
        await Claimed(task, "tree", "w1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Built).ToMessage());
        var proof = await Accept(task);
        await Pinned(task, proof, new { name = "unit", run = "verify", minutes = 5 });
        await Ask("note", new { task, text = Also }, seat: "desktop");
        await Landed(task, proof);
        await Returned("tree");
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == "task.cancelled@1");
    }

    // Each of them wrote part of what is read, so a reader of any of their makers is no independent one.
    [Fact]
    public async Task A_reader_of_plain_work_avoids_every_writer_it_had_the_latest_first()
    {
        var task = await Leading("w1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", null, "The provider ended.").ToMessage());
        await Becomes(task, "ready");
        var claim = Ask("claim", new { task }, seat: "desktop");
        await Begin(await Take(runtime, Start), "w2");
        await claim;
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w2", Notice).ToMessage());
        var read = await Room("r1", reader: true);
        Assert.Equal(["w2", "w1"], ((Value.Texts)read.Message.Message.Attrs["avoid"]!).V.ToArray());
    }
}
