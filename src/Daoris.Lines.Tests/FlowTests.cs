using Daoris.Agents;
using Daoris.Delivery;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>How a line ends: the owner's stop of its run, an ask that changes nothing, a part once its line is Done, and what a stopped line leaves.</summary>
[Trait("Category", "Process")]
public class FlowTests
{
    static CancellationToken Bound => World.Bound;
    static async Task<Answer> Press(World world, IRowSource rows, string id, string verb, Daoris.Kernel.Actor? by = null)
    {
        var row = await World.RowWhere(rows, r => r.Id == id && r.Acts.Any(a => a.Verb == verb));
        return await rows.PressAsync(new Press(row.Id, verb, null, row.Version, by ?? world.Actors.Owner), Bound);
    }

    [Fact]
    public async Task What_an_actor_holding_operate_does_is_recorded_under_that_actor_never_as_the_owner_and_only_roots_word_carries_a_level()
    {
        using var world = new World();
        var line = await world.Start("Hold", "stub:hold");   // the first turn is held until `release` exists
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        await world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", Daoris.Kernel.Acts.Operate, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Owner, Bound);
        await world.Lines.SayAsync(line, "from the assistant", Level.Now, helper, Bound);
        var said = world.Facts(line).OfType<Said>().Single(s => s.Words == "from the assistant");
        Assert.Equal(("assistant", Level.Ordinary), (said.By, said.Level));
        await world.Until(line, f => f.OfType<PartOpened>().Any(), "the part opened");
        var row = await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.Acts.Any(a => a.Verb == "stop-turn"));
        Assert.Null((await world.Lines.Rows.PressAsync(new Press(row.Id, "stop-turn", null, row.Version, helper), Bound)).Refusal);
        Assert.Equal(helper.Id, world.Facts(line).OfType<TurnStopped>().Single().By);
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
    }

    [Fact]
    public async Task The_owner_stopping_a_run_sends_its_line_back_to_the_builder_who_submits_again_and_a_stopped_lines_tidy_keeps_its_unlanded_branch_and_drops_its_proof()
    {
        using var world = new World(declaration: """{ "checks": [ { "name": "reader", "role": "reader" } ] }""");   // a reader nobody is seated for: the run waits on it
        var line = await world.Start("Add b", "stub:build b.txt feature");
        var run = line;
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the commit submitted");
        await world.Delivery.LookAsync(Bound);
        Assert.Null((await Press(world, world.Delivery.Rows, run.Value, "stop")).Refusal);

        await world.Until(line, f => f.OfType<Said>().Any(s => s.By == "delivery"), "the stop told to the builder");
        Assert.Equal((Step.Red, 0), (world.Delivery.Judge(run).Step, world.Facts(line).OfType<Stopped>().Count()));   // the line goes on
        await world.Until(line, f => f.OfType<Settled>().Count() == 2, "the builder's turn on it");
        Assert.DoesNotContain(world.Facts(line).OfType<Said>(), s => s.Key == Line.NudgeKey);   // not a red the streak counts: it waits for the owner's word
        await World.RowWhere(world.Lines.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.story.red.stopped");   // said in the catalogue's words
        await world.Lines.SayAsync(line, "stub:build c.txt again", Level.Ordinary, world.Actors.Owner, Bound);
        await world.Until(line, f => f.OfType<Submitted>().Count() == 2, "the builder submitted again");

        world.Repo.Git("branch", "prove/" + run.Value, world.Facts(line).OfType<Submitted>().Last().Commit);   // the proof copy's branch a gate leaves, its tip unlanded
        Assert.Null((await Press(world, world.Lines.Rows, $"line/{line.Value}", "stop")).Refusal);
        await world.Until(line, f => f.OfType<Tidied>().Any(), "the stopped line tidied");

        Assert.Equal(("", line.Value), (world.Repo.Git("branch", "--list", "prove/" + run.Value).Trim(), world.Repo.Git("branch", "--list", line.Value).Trim().TrimStart('*', '+', ' ')));   // its proof goes, its work stays
        Assert.Equal(line.Value, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "fact" && r.Title.Words?.Key == "lines.fact.kept")).Title.Words!.Args!["branch"]);
        var why = (await World.RowWhere(world.Lines.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.story.stopped")).Title.Words!.Parts!["why"];
        Assert.Equal("lines.stopped.owner", why.Key);   // worded by who stopped it
    }

    static Task Grant(World world, string act, string place) =>
        world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", act, null, place, null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Owner, Bound);

    [Fact]
    public async Task A_whole_line_stop_declines_with_nothing_landed_so_it_needs_close_and_an_actor_without_it_is_refused()
    {
        using var world = new World();
        var line = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));

        var refused = (await Press(world, world.Lines.Rows, $"line/{line.Value}", "stop", helper)).Refusal!;

        Assert.Equal(("lines.refused.stop.permission", "close"), (refused.Key, refused.Args!["act"]));
        Assert.DoesNotContain(world.Facts(line), f => f is Stopped);
    }

    [Fact]
    public async Task A_word_sent_now_and_a_level_need_interrupt_at_the_lines_repository_place_and_a_rule_there_applies()
    {
        using var world = new World { PlaceOverride = "machine/ws/r" };
        var line = await world.Start("Wait", "stub:wait");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        await Grant(world, Daoris.Kernel.Acts.Operate, "machine");
        await world.Lines.SayAsync(line, "later", Level.Ordinary, world.Actors.Owner, Bound);

        var refused = (await world.Lines.Rows.PressAsync(new Press($"word/{line.Value}/1", "send-now", null, null, helper), Bound)).Refusal!;
        Assert.Equal(("lines.refused.send-now.permission", "interrupt"), (refused.Key, refused.Args!["act"]));

        await Grant(world, "interrupt", "machine/ws/r");   // a rule at the repository's place
        Assert.Null((await world.Lines.Rows.PressAsync(new Press($"word/{line.Value}/1", "send-now", null, null, helper), Bound)).Refusal);
        await world.Lines.SayAsync(line, "now", Level.Now, helper, Bound);
        Assert.Equal(Level.Now, world.Facts(line).OfType<Said>().Single(s => s.Words == "now").Level);
    }

    [Fact]
    public async Task A_whole_line_stop_is_worded_by_the_actor_that_pressed_it_and_never_as_the_owners()
    {
        using var world = new World();
        var line = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        await Grant(world, "close", "machine");

        Assert.Null((await Press(world, world.Lines.Rows, $"line/{line.Value}", "stop", helper)).Refusal);

        var why = (await World.RowWhere(world.Lines.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.story.stopped")).Title.Words!.Parts!["why"];
        Assert.Equal(("lines.stopped.by", "assistant"), (why.Key, why.Args!["by"]));
    }

    [Fact]
    public async Task An_actor_holding_interrupt_carries_a_level_and_the_turn_it_stops_is_recorded_under_that_actor_while_one_without_it_never_does()
    {
        using var world = new World();
        var line = await world.Start("Hold", "stub:hold");
        var helper = world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("assistant"));
        foreach (var act in new[] { Daoris.Kernel.Acts.Operate, "interrupt" })
            await world.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", act, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), world.Actors.Owner, Bound);
        await world.Until(line, f => f.OfType<PartOpened>().Any(), "the part opened");

        await world.Lines.SayAsync(line, "stop what you do", Level.Now, helper, Bound);

        Assert.Equal(Level.Now, world.Facts(line).OfType<Said>().Single(s => s.Words == "stop what you do").Level);
        await world.Until(line, f => f.OfType<TurnStopped>().Any(), "the turn stopped");
        Assert.Equal(helper.Id, world.Facts(line).OfType<TurnStopped>().Single().By);
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
    }

    [Fact]
    public async Task A_builder_that_says_its_ask_changes_nothing_is_nudged_no_more_and_Finish_ends_the_line_done_with_nothing_to_land()
    {
        using var world = new World();
        var line = await world.Start("Look", "Say what main holds and change nothing. stub:hold");   // the first turn is held until `release` exists
        var done = world.Spy.Started.Last(r => r.Prompt.Contains("stub:hold")).Tools.Single(t => t.Name == "done");
        Assert.StartsWith("Noted", await done.Handler(new Dictionary<string, string> { ["why"] = "it asks for a report only" }, Bound));
        File.WriteAllText(Path.Combine(world.StubHome, "release"), "");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the turn's end");

        Assert.DoesNotContain(world.Facts(line).OfType<Said>(), s => s.Key == Line.NudgeKey);   // it said it is done: no word asks it to commit
        await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.State == RowState.NeedsYou && r.WaitsOn?.Words?.Key == "lines.waits.done");   // the owner is told Finish ends it
        var refused = (await Press(world, world.Lines.Rows, $"line/{line.Value}", "finish", world.Actors.Mint(Daoris.Kernel.ActorKind.Agent, null, new Daoris.Kernel.ActorScope("builder")))).Refusal!;
        Assert.Equal(("lines.refused.finish.permission", "close"), (refused.Key, refused.Args!["act"]));   // no permission for close
        Assert.Null((await Press(world, world.Lines.Rows, $"line/{line.Value}", "finish")).Refusal);
        await World.RowWhere(world.WorkRows("quest"), r => r.State == RowState.Done);
        await World.RowWhere(world.Lines.Rows, r => r.Id == $"line/{line.Value}" && r.State == RowState.Done);
        await World.RowWhere(world.Lines.Rows, r => r.Kind == "story" && r.Title.Words?.Key == "lines.story.unchanged");
        Assert.Empty(world.Facts(line).OfType<Requested>());
    }

    [Fact]
    public async Task Done_is_refused_once_the_copy_holds_a_change()
    {
        using var world = new World();
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Submitted>().Any(), "the commit submitted");
        var done = world.Spy.Started.Last().Tools.Single(t => t.Name == "done");

        Assert.StartsWith("Not noted", await done.Handler(new Dictionary<string, string> { ["why"] = "nothing to change" }, Bound));
        Assert.Empty(world.Facts(line).OfType<SaidDone>());
    }

    [Fact]
    public async Task A_part_ends_when_its_line_lands_and_an_ask_it_left_open_is_withdrawn_and_none_is_raised_after()
    {
        using var world = new World();
        var landing = await new Daoris.Kernel.Leases(new Daoris.Kernel.FileStore(world.Scratch.Sub("leases")), world.Clock).TakeAsync("land.r.main", 1, "someone else", "landing", "other", Bound);   // the run waits for its line: delivery asks for the land at once, and would land before the say raises its question
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        await world.Lines.SayAsync(line, """stub:ask Bash {"command":"rm -rf out"}""", Level.Ordinary, world.Actors.Owner, Bound);
        var card = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou);

        await landing.DisposeAsync();
        await world.Delivery.LookAsync(Bound);   // the run lands the commit while the ask waits
        await World.RowWhere(world.WorkRows("question"), r => r.Id == card.Id && r.State == RowState.Off);   // withdrawn
        await world.Until(line, f => f.OfType<PartEnded>().Any(), "the part ended");
        var later = await world.Spy.Started.Last().AskPermission(new PermissionAsk("Bash", """{"command":"ls"}"""), Bound);
        Assert.Equal(VerdictKind.Deny, later.Kind);
        Assert.DoesNotContain(world.Facts(line).OfType<TurnEnded>(), t => t.Part > 1);
    }

    [Fact]
    public async Task A_line_withdraws_its_open_asks_as_soon_as_its_landing_is_seen_before_the_slower_calls_it_makes_under_its_lock()
    {
        using var world = new World();
        var close = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Work.HoldExit = close.Task;   // the quest's close, the first slow call under the lock, does not return
        var line = await world.Start("Add b", "stub:build b.txt feature");
        await world.Until(line, f => f.OfType<Settled>().Any(), "the first turn's end");
        await world.Lines.SayAsync(line, """stub:ask Bash {"command":"rm -rf out"}""", Level.Ordinary, world.Actors.Owner, Bound);
        var card = await World.RowWhere(world.WorkRows("question"), r => r.Kind == "question" && r.State == RowState.NeedsYou);

        await world.Delivery.LookAsync(Bound);
        await world.Until(line, f => f.OfType<LandedOn>().Any(), "the landing seen");
        await World.RowWhere(world.WorkRows("question"), r => r.Id == card.Id && r.State == RowState.Off);   // withdrawn while the close still waits
        Assert.DoesNotContain(world.Facts(line), f => f is Closed);

        close.SetResult();
        await world.Until(line, f => f.OfType<Closed>().Any(), "the line closed");
    }
}
