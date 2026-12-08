using Daoris.Drivers;
using Daoris.Delivery;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Sessions.Tests;

/// <summary>How a session ends: root's stop of its landing, an ask that changes nothing, a part once its session is Done, and what a stopped session leaves.</summary>
[Trait("Category", "Process")]
public class FlowTests
{
    static CancellationToken Bound => World.Bound;
    static async Task<Answer> Press(World world, IRowSource rows, string id, string verb, Daoris.Kernel.Actor? by = null)
    {
        var row = await World.RowWhere(rows, r => r.Id == id && r.Acts.Any(a => a.Verb == verb));
        return await rows.PressAsync(new Press(row.Id, verb, null, row.Version, by ?? world.Actors.Root), Bound);
    }

    [Fact]
    public async Task What_an_actor_holding_operate_does_is_recorded_under_that_actor_never_as_root_and_only_roots_word_carries_a_level()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");   // the first turn is held until `release` exists
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        await world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", Daoris.Kernel.Acts.Operate, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Root, Bound);
        await world.SessionManager.SayAsync(session, "from the assistant", Level.Now, helper, Bound);
        var said = world.Facts(session).OfType<Said>().Single(s => s.Words == "from the assistant");
        Assert.Equal((helper.Id, Level.Ordinary), (said.By, said.Level));
        await world.Until(session, f => f.OfType<PartOpened>().Any(), "the part opened");
        var row = await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.Acts.Any(a => a.Verb == "stop-turn"));
        Assert.Null((await world.SessionManager.Rows.PressAsync(new Press(row.Id, "stop-turn", null, row.Version, helper), Bound)).Refusal);
        Assert.Equal(helper.Id, world.Facts(session).OfType<TurnStopped>().Single().By);
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
    }

    static Task Grant(World world, string act, string place) =>
        world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", act, null, place, null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Root, Bound);

    [Fact]
    public async Task A_whole_session_stop_declines_with_nothing_landed_so_it_needs_close_an_actor_without_it_is_refused_and_one_with_it_is_worded_by_that_actor_and_never_as_roots()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));

        var refused = (await Press(world, world.SessionManager.Rows, $"line/{session.Value}", "stop", helper)).Refusal!;

        Assert.Equal(("lines.refused.stop.permission", "close"), (refused.Key, refused.Args!["act"]));
        Assert.DoesNotContain(world.Facts(session), f => f is Stopped);

        await Grant(world, "close", "machine");
        Assert.Null((await Press(world, world.SessionManager.Rows, $"line/{session.Value}", "stop", helper)).Refusal);
        var why = (await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.stopped.by")).Title.Words!;
        Assert.Equal(("lines.stopped.by", "actor.holder.alone"), (why.Key, why.Parts!["by"].Key));
    }

    [Fact]
    public async Task A_word_sent_now_and_a_level_need_interrupt_at_the_sessions_repository_place_and_a_rule_there_applies()
    {
        using var world = new World { PlaceOverride = "machine/ws/r" };
        var session = await world.Start("Wait", "stub:wait");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        await Grant(world, Daoris.Kernel.Acts.Operate, "machine");
        await world.SessionManager.SayAsync(session, "later", Level.Ordinary, world.Actors.Root, Bound);

        var refused = (await world.SessionManager.Rows.PressAsync(new Press($"word/{session.Value}/1", "send-now", null, null, helper), Bound)).Refusal!;
        Assert.Equal(("lines.refused.send-now.permission", "interrupt"), (refused.Key, refused.Args!["act"]));

        await Grant(world, "interrupt", "machine/ws/r");   // a rule at the repository's place
        Assert.Null((await world.SessionManager.Rows.PressAsync(new Press($"word/{session.Value}/1", "send-now", null, null, helper), Bound)).Refusal);
        await world.SessionManager.SayAsync(session, "now", Level.Now, helper, Bound);
        Assert.Equal(Level.Now, world.Facts(session).OfType<Said>().Single(s => s.Words == "now").Level);
    }

    [Fact]
    public async Task An_actor_holding_interrupt_carries_a_level_and_the_turn_it_stops_is_recorded_under_that_actor_while_one_without_it_never_does()
    {
        using var world = new World();
        var session = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        foreach (var act in new[] { Daoris.Kernel.Acts.Operate, "interrupt" })
            await world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", act, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Root, Bound);
        await world.Until(session, f => f.OfType<PartOpened>().Any(), "the part opened");

        await world.SessionManager.SayAsync(session, "stop what you do", Level.Now, helper, Bound);

        Assert.Equal(Level.Now, world.Facts(session).OfType<Said>().Single(s => s.Words == "stop what you do").Level);
        await world.Until(session, f => f.OfType<TurnStopped>().Any(), "the turn stopped");
        Assert.Equal(helper.Id, world.Facts(session).OfType<TurnStopped>().Single().By);
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
    }
}
