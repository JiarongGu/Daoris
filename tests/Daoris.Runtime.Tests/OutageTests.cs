using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

/// <summary>A provider that serves nobody for a while costs the work only time, where the role has no other cast for it (note 41).</summary>
public sealed class OutageTests
{
    // No other timer of the runtime falls due at a multiple of this.
    static readonly Policy Policy = new(Rig.Ending) { Outage = TimeSpan.FromSeconds(77), Outages = 3 };
    const string OnlyStops = """
        { "version": 1, "defaults": { "cast": { "provider": "scripted" }, "onLimit": ["stop"] }, "roles": { "builder": {} } }
        """;

    readonly Scripted builder = WaitFixture.Held();

    void Fail(int turn, Outage outage = Outage.Passing) => builder.Current.Report(Report.TurnEnded.ProviderFailure(turn, "busy", outage));

    [Fact]
    public async Task A_passing_outage_is_sat_out_on_the_same_run_longer_each_time_and_only_so_often()
    {
        await using var rig = await Rig.Open(Policy, builder);
        var id = await rig.Running();
        for (var turn = 1; turn <= Policy.Outages; turn++)
        {
            Fail(turn);
            await rig.Advance(Policy.Outage * (1 << (turn - 1)));
            await rig.Ran(id, turn + 1);
            Assert.Equal(Entry.Continue, builder.Turns.Last().Input.Kind);
        }

        Fail(Policy.Outages + 1);

        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        Assert.Single(builder.Starts);
        Assert.Empty(rig.Service.Accounts);
    }

    [Theory]
    [InlineData(Outage.Lasting, false)]
    [InlineData(Outage.Passing, true)]
    public async Task Nothing_is_sat_out_where_time_does_not_help_or_the_role_does_not_wait(Outage outage, bool stops)
    {
        await using var rig = await (stops ? Rig.Open(OnlyStops, Policy, builder) : Rig.Open(Policy, builder));
        var id = await rig.Running();
        var ran = await rig.Ran(id, 1);

        Fail(1, outage);

        var next = (await rig.Until(m => Rig.Written(Became, id)(m), ran.Seq))[^1];
        Assert.True(Rig.Became(id, SessionState.WaitingOnPerson)(next), next.Message.Body);
    }

    [Fact]
    public async Task The_persons_message_ends_the_pause_and_follows_the_turn_that_was_cut()
    {
        await using var rig = await Rig.Open(Policy, builder);
        var id = await rig.Running();
        var ran = await rig.Ran(id, 1);
        Fail(1);
        await rig.Until(Rig.Became(id, SessionState.Starting), ran.Seq);

        await rig.SayAndRun(id, "any news?", 2);

        Assert.Equal(Entry.Continue, builder.Turns.Last().Input.Kind);
        builder.Current.End("yielded");
        Assert.Equal("any news?", (await rig.Input(id, 3, builder)).Text);
        Assert.Single(builder.Starts);
    }

    [Theory]
    [InlineData("providerFailed")]
    [InlineData("overflow")]
    public async Task A_reading_the_provider_did_not_finish_fails_at_once_with_why(string reason)
    {
        await using var rig = await Rig.Open(Policy, builder);
        var start = rig.Starting("read it", folder: "/agent-home/copies/copy");
        var id = (await rig.Work.CallAsync(start with { Attrs = start.Attrs.With("lease", "copy").With("readOnly", "true") })
            .WaitAsync(Patience.Token)).Reply!.Message.Subject;
        await rig.Ran(id, 1);

        builder.Current.End(reason, "no answer");

        Assert.Equal("no answer", Rig.Body((await rig.Until(Rig.Written(Closed, id)))[^1])["failed"]!.ToString());
    }

    [Fact]
    public void Only_its_own_timer_ends_a_pause_and_a_stop_leaves_nothing_to_wake()
    {
        var s = Rig.Fold(new Session("s") { State = SessionState.Working, Resident = true, Run = 1 },
            new SessionFact.Entered("s", new(1, Entry.Brief, "build")), new SessionFact.TurnStarted("s", 1, 1, 1));
        var ended = new SessionFact.TurnEnded("s", 1, 1, null, "providerFailed") { Detail = "busy", Outage = Outage.Passing };

        var step = Machine.On(s, null, new Input.LimitDecided(new Input.FromRun(1, ended), new(null, null)) { Pause = Policy.Outage });

        var paused = step.After(s);
        Assert.Equal((1, Policy.Outage), Assert.IsType<Do.Backoff>(Assert.Single(step.Then)).Outage);
        Assert.Equal((Stand.Resource, "outage"), (Standing.Of(paused).Is, Standing.Of(paused).Reason));
        Assert.Empty(Machine.On(paused, null, new Input.Retry(paused.Attempt, 1, 0)).Written);
        var timer = new Input.Retry(paused.Attempt, 1, 1);
        var again = Machine.On(paused, null, timer).After(paused);
        Assert.Equal((SessionState.Working, 2, true), (again.State, again.Turn, again.Turning));
        Assert.Empty(Machine.On(again, null, timer).Written);
        var stopping = Machine.On(paused, new Verb.Stop(), new Verb.Stop()).After(paused);
        Assert.Equal(SessionState.Stopping, stopping.State);
        Assert.Empty(Machine.On(stopping, null, timer).Written);
    }
}
