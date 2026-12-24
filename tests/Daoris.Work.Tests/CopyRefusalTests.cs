using System.Text.Json;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// Copies says of each refusal whether asking again can mend it (CopyRefusedException.Settles). Work goes by that, not by the words.
public sealed partial class BoardTests
{
    int Takes() => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == CopiesService.Take);

    async Task RefuseCopy(string code, string why)
    {
        var take = await Take(copies, CopiesService.Take);
        await Answer(copies, take, new(CopiesService.Refused, take.Message.Message.Subject) { Text = why, Attrs = Attrs.None.With("code", code) });
    }

    static int Said(JsonElement task, string why) =>
        task.GetProperty("notes").EnumerateArray().Count(n => n.GetProperty("text").GetString()!.Contains(why));

    [Theory]
    [InlineData(CopyRefusedException.Invalid, 1)]
    [InlineData(CopyRefusedException.Setup, 2)]
    [InlineData(CopyRefusedException.Failed, 6)]
    public async Task A_refused_copy_is_asked_for_again_until_Copies_own_rule_settles_it_across_a_restart(string code, int settles)
    {
        const string Why = "Git lock at /work/.git/index.lock";
        var task = await OpenWork();
        for (var n = 1; n < settles; n++)
        {
            await RefuseCopy(code, Why);
            Assert.Equal("staffing", await Status(task));
            if (n == 3) await Restart();
            else await Retry();
        }
        await RefuseCopy(code, Why);
        var held = await Settles(task, "ready");
        Assert.Contains(Why, held.GetProperty("notes")[0].GetProperty("text").GetString());
        clock.Now += TimeSpan.FromMinutes(2);
        await Ask("status", new { task });
        Assert.Equal((settles, 0), (Takes(), Starts()));
    }

    [Fact]
    public async Task A_moments_lock_does_not_end_plain_work()
    {
        const string Why = "Git lock at /work/.git/index.lock";
        var task = await OpenWork();
        for (var n = 0; n < 3; n++)
        {
            await RefuseCopy(CopyRefusedException.Failed, Why);
            await Retry();
        }
        await Begin(await Room(), "w1");
        var working = await Ask("status", new { task });
        Assert.Equal(("working", 1), (working.GetProperty("status").GetString(), Said(working, Why)));
    }

    // The words of a full budget differ each time by the bytes they count. That is one wait, said once and left longer each time.
    [Fact]
    public async Task A_full_budget_waits_without_giving_up_or_filling_the_record_and_can_be_paused()
    {
        const string Why = "against a budget of 10 bytes";
        var task = await OpenWork();
        for (var n = 0; n < 9; n++)
        {
            await RefuseCopy(CopyRefusedException.Full, $"Copies holds {11 + n} bytes {Why}");
            // Work has the refusal on record, and its next try set, before time goes by.
            Assert.Equal("staffing", await Status(task));
            if (n < 8) clock.Now += TimeSpan.FromMinutes(1);
        }
        clock.Now += TimeSpan.FromSeconds(5);
        var waiting = await Ask("status", new { task });
        Assert.Equal(("staffing", 1, 9), (waiting.GetProperty("status").GetString(), Said(waiting, Why), Takes()));
        Assert.Equal((Stand.Resource, "retry"), (await Stands(task) is var stands ? (stands.Is, stands.Reason) : default));

        await Ask("pause", new { task }, seat: "desktop");
        Assert.True((await Settles(task, "ready")).GetProperty("paused").GetBoolean());
        clock.Now += TimeSpan.FromMinutes(5);
        await Ask("status", new { task });
        Assert.Equal(9, Takes());
        await Ask("resume", new { task }, seat: "desktop");
        await Begin(await Room(), "w1");
        Assert.Equal("working", await Status(task));
    }

    [Theory]
    [InlineData(CopyRefusedException.Full, false)]
    [InlineData(CopyRefusedException.Invalid, true)]
    public async Task A_claim_waits_out_a_full_budget_and_hears_at_once_what_cannot_succeed(string code, bool settled)
    {
        var task = await Open();
        var claim = Ask("claim", new { task }, refused: settled);
        await RefuseCopy(code, "the reason");
        if (settled)
        {
            Assert.Contains("the reason", (await claim).GetString());
            Assert.Equal("ready", await Status(task));
            return;
        }
        await Retry();
        await RefuseCopy(code, "the reason");
        await Retry();
        await StartedAs(task, "one", "w1");
        await claim;
        Assert.Equal("working", await Status(task));
    }

    async Task StartedAs(string task, string lease, string session)
    {
        var start = await OfferCopy(lease);
        await runtime.SendAdmittedAsync(new SessionFact.Requested(session, "maker", new(null, "lib"), $"/agent-home/copies/{lease}",
            start.Message.Message.Body, null) { Lease = lease, Task = task }.ToMessage());
        await Answer(runtime, start, new(Started, session));
    }

    // A finished draft is not handed to the person unread because the disk was full, or a file was held, for a moment.
    [Theory]
    [InlineData(CopyRefusedException.Full)]
    [InlineData(CopyRefusedException.Failed)]
    public async Task A_reader_waits_for_its_room_where_Copies_says_the_refusal_passes(string code)
    {
        var task = await Leading("w1");
        await Fact(new SessionFact.Closed("w1", Notice));
        for (var n = 0; n < 2; n++)
        {
            await RefuseCopy(code, "not now");
            await Retry();
        }
        await Begin(await Room("r1", reader: true), "r1", reader: true);
        await Fact(new SessionFact.Closed("r1", Passing, Reader: Clean));
        await RoomBack("r1");
        await RoomBack();
        await Settles(task, "done");
    }
}
