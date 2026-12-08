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

    [Fact]
    public async Task The_root_stopping_a_run_sends_its_session_back_to_the_builder_who_submits_again_and_a_stopped_sessions_tidy_keeps_its_unlanded_branch_and_drops_its_proof()
    {
        using var world = new World(declaration: """{ "checks": [ { "name": "reader", "role": "reader" } ] }""");   // a reader nobody is seated for: the landing waits on it
        var session = await world.Start("Add b", "stub:build b.txt feature");
        var ledger = session;
        await world.Until(session, f => f.OfType<Submitted>().Any(), "the commit submitted");
        await world.Delivery.LookAsync(Bound);
        Assert.Null((await Press(world, world.Delivery.Rows, ledger.Value, "stop")).Refusal);

        await world.Until(session, f => f.OfType<Said>().Any(s => s.By == "delivery"), "the stop told to the builder");
        Assert.Equal((Step.Red, 0), (world.Delivery.Judge(ledger).Step, world.Facts(session).OfType<Stopped>().Count()));   // the session goes on
        await world.Until(session, f => f.OfType<Settled>().Count() == 2, "the builder's turn on it");
        Assert.DoesNotContain(world.Facts(session).OfType<Said>(), s => s.Key == Session.NudgeKey);   // not a red the streak counts: it waits for root's word
        await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.story.red.stopped");   // said in the catalogue's words
        await world.SessionManager.SayAsync(session, "stub:build c.txt again", Level.Ordinary, world.Actors.Root, Bound);
        await world.Until(session, f => f.OfType<Submitted>().Count() == 2, "the builder submitted again");

        world.Repo.Git("branch", "prove/" + ledger.Value, world.Facts(session).OfType<Submitted>().Last().Commit);   // the proof copy's branch a gate leaves, its tip unlanded
        Assert.Null((await Press(world, world.SessionManager.Rows, $"line/{session.Value}", "stop")).Refusal);
        await world.Until(session, f => f.OfType<Tidied>().Any(), "the stopped line tidied");

        Assert.Equal(("", session.Value), (world.Repo.Git("branch", "--list", "prove/" + ledger.Value).Trim(), world.Repo.Git("branch", "--list", session.Value).Trim().TrimStart('*', '+', ' ')));   // its proof goes, its work stays
        Assert.Equal(session.Value, (await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "fact" && r.Title.Words?.Key == "lines.fact.kept")).Title.Words!.Args!["branch"]);
        var why = (await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.stopped.by")).Title.Words!;
        Assert.Equal(("lines.stopped.by", "actor.root"), (why.Key, why.Parts!["by"].Key));   // worded by who stopped it, one wording for every actor, which the window translates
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

    [Fact]
    public async Task A_builder_that_says_its_ask_changes_nothing_is_nudged_no_more_and_Finish_ends_the_session_done_with_nothing_to_land()
    {
        using var world = new World();
        var session = await world.Start("Look", "Say what main holds and change nothing. stub:hold");   // the first turn is held until `release` exists
        var done = world.Spy.Started.Last(r => r.Prompt.Contains("stub:hold")).Tools.Single(t => t.Name == "done");
        Assert.StartsWith("Noted", await done.Handler(new Dictionary<string, string> { ["why"] = "it asks for a report only" }, Bound));
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(session, f => f.OfType<Settled>().Any(), "the turn's end");

        Assert.DoesNotContain(world.Facts(session).OfType<Said>(), s => s.Key == Session.NudgeKey);   // it said it is done: no word asks it to commit
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.State == RowState.NeedsYou && r.WaitsOn?.Words?.Key == "lines.waits.done");   // root is told Finish ends it
        var refused = (await Press(world, world.SessionManager.Rows, $"line/{session.Value}", "finish", world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("builder")))).Refusal!;
        Assert.Equal(("lines.refused.finish.permission", "close"), (refused.Key, refused.Args!["act"]));   // no permission for close
        Assert.Null((await Press(world, world.SessionManager.Rows, $"line/{session.Value}", "finish")).Refusal);
        await World.RowWhere(world.WorkRows("ask"), r => r.State == RowState.Done);
        await World.RowWhere(world.SessionManager.Rows, r => r.Id == $"line/{session.Value}" && r.State == RowState.Done);
        await World.RowWhere(world.SessionManager.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.story.unchanged");
        Assert.Empty(world.Facts(session).OfType<Requested>());
    }

    [Fact]
    public async Task Done_is_refused_once_the_copy_holds_a_change()
    {
        using var world = new World();
        var session = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(session, f => f.OfType<Submitted>().Any(), "the commit submitted");
        var done = world.Spy.Started.Last().Tools.Single(t => t.Name == "done");

        Assert.StartsWith("Not noted", await done.Handler(new Dictionary<string, string> { ["why"] = "nothing to change" }, Bound));
        Assert.Empty(world.Facts(session).OfType<SaidDone>());
    }

    [Fact]
    public async Task A_part_ends_and_every_ask_and_say_it_left_open_is_withdrawn_as_its_sessions_landing_is_seen_before_the_slower_calls_under_the_lock_and_none_is_raised_after()
    {
        using var world = new World();
        var landing = await world.Scheduler.TakeAsync(Daoris.Kernel.AdmissionRequest.Key("land.r.main", "someone else"), Bound);   // the landing waits for its line: delivery asks for the land at once, and would land before the say and the ask stand
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Work.HoldExit = close.Task;   // the session's close, the first slow call under the lock, does not return
        var session = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(session, f => f.OfType<Settled>().Any(), "the first turn's end");
        Assert.Equal("told", await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "done, I think" }, Bound));
        var said = world.Questions(session).Single();
        await world.SessionManager.SayAsync(session, """stub:ask Bash {"command":"rm -rf out"}""", Level.Ordinary, world.Actors.Root, Bound);
        var card = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou);
        await landing.DisposeAsync();
        await world.Delivery.LookAsync(Bound);
        await world.Until(session, f => f.OfType<LandedOn>().Any(), "the landing seen");
        await World.RowWhere(world.WorkRows("question"), r => r.Id == card.Id && r.State == RowState.Off);   // withdrawn while the close still waits
        Assert.Equal("withdrawn by its asker", (await world.Work.HeardAsync(said, Bound).WaitAsync(World.Patience)).Words);   // so is the say: a wait that must end, a hang is the failure
        Assert.DoesNotContain(world.Facts(session), f => f is Closed);
        Assert.NotEqual("told", await world.Spy.Started.Last().Tools.Single(t => t.Name == "say").Handler(new Dictionary<string, string> { ["words"] = "too late" }, Bound));   // a say after the landing is seen is refused

        close.SetResult();
        await world.Until(session, f => f.OfType<Closed>().Any() && f.OfType<PartEnded>().Any(), "the line closed and the part ended");
        Assert.Equal(ReplyKind.Deny, (await world.Spy.Started.Last().AskPermission(new PermissionAsk("Bash", """{"command":"ls"}"""), Bound)).Kind);
        Assert.DoesNotContain(world.Facts(session), f => f is TurnEnded { Part: > 2 });   // the word asked while the session was parked woke part 2, whose turn the landing ends; no part comes after
    }
}
