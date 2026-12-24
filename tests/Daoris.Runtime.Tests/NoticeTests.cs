using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>What the runtime tells a session later comes to it once: a reset is due, its run may park, words wait. The kernel gives such a notice out for one
/// lease and never again (note 43).</summary>
public sealed class NoticeTests
{
    readonly Scripted builder = Held();

    [Theory]
    [InlineData("move")]
    [InlineData("reset")]
    [InlineData("park")]
    [InlineData("words")]
    public async Task A_notice_the_session_gets_to_after_its_lease_still_counts_once(string notice)
    {
        await using var rig = await Rig.Open(notice == "reset" ? Accounts.Replace("\"defaults\": {", """ "defaults": { "onLimit":["wait"],""") : Accounts,
            drivers: builder);
        var id = await rig.Running();
        if (notice is "move" or "reset") await Limited(rig, id, otherToo: notice == "move");
        else await rig.Yield(id, builder.Current);
        var (turns, before) = (builder.Turns.Count, rig.Record()[^1].Seq);

        var busy = await Busy(rig, id);
        if (notice == "words")
        {
            var said = rig.Call(Say, id, "and this");
            await Received(rig);
            var after = await Busy(rig, id, waits: false);
            busy.SetResult();
            await said;
            busy = after;
        }
        else await rig.SleepUntil(Due(rig, id, notice == "park" ? RuntimeProtocol.Park : Reset));
        await Lapse(rig, id);
        busy.SetResult();

        if (notice == "park") await rig.Until(Rig.Written(RunClosed, id), before).WaitAsync(TimeSpan.FromSeconds(10));
        else await rig.Ran(id, turns + 1).WaitAsync(TimeSpan.FromSeconds(10));
        await rig.Service.AttemptAsync(id).WaitAsync(Patience.Token);
        Assert.Equal(notice == "park" ? turns : turns + 1, builder.Turns.Count);
        if (notice == "move") Assert.Equal("day", builder.Starts.Last().Cast.Account);
    }

    [Fact]
    public async Task A_stop_right_behind_a_late_reset_lets_no_turn_begin_and_the_next_words_go_to_the_account_that_is_ready()
    {
        await using var rig = await Rig.Open(Accounts, drivers: builder);
        var id = await rig.Running();
        await Limited(rig, id, otherToo: true);
        var busy = await Busy(rig, id);
        await rig.SleepUntil(Due(rig, id, Reset));
        await Lapse(rig, id);
        var stop = rig.Call(Stop, id);
        await Received(rig);
        busy.SetResult();

        Assert.Equal(CarriedOut, (await stop.WaitAsync(TimeSpan.FromSeconds(10))).Reply?.Message.Kind);
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        Assert.Equal(2, builder.Turns.Count);
        await rig.Call(Resume, id);
        await rig.SayAndRun(id, "go on", 3).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(("day", "go on"), (builder.Starts.Last().Cast.Account, builder.Turns.Last().Input.Text));
    }

    /// <summary>It waits parked for the first account's reset. With both limited, that reset also takes it back there from the other one.</summary>
    async Task Limited(Rig rig, string id, bool otherToo)
    {
        var reset = rig.Clock.Now.AddMinutes(10);
        Limit(builder, reset);
        if (otherToo)
        {
            await rig.Ran(id, 2);
            Limit(builder, reset.AddHours(2));
        }
        await rig.Until(Rig.Written(Waiting, id));
        await WaitFixture.Park(rig, id);
    }

    static DateTimeOffset Due(Rig rig, string id, string kind) => rig.Record().Last(Rig.Written(kind, id)).Message.Due!.Value;

    /// <summary>The session has something else in hand until the test ends it, and whatever comes meanwhile stays in its inbox.</summary>
    static async Task<TaskCompletionSource> Busy(Rig rig, string id, bool waits = true)
    {
        if (waits) await rig.Service.AttemptAsync(id).WaitAsync(Patience.Token);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(rig.Service.LifeOf(id)!.Post(new Life.Lookup<bool>(async (_, _) =>
        {
            await release.Task.WaitAsync(Patience.Token);
            return true;
        })));
        return release;
    }

    /// <summary>The runtime takes requests in order. This one answered, those sent before it are in their session's inbox.</summary>
    static Task Received(Rig rig) => rig.Call(Context, "nobody");

    /// <summary>The session holds the notice, and its lease passes.</summary>
    static async Task Lapse(Rig rig, string id)
    {
        await rig.Service.LifeOf(id)!.Reading!.WaitAsync(Patience.Token);
        await rig.SleepUntil(rig.Clock.Now + Rig.DirectLease);
    }
}
