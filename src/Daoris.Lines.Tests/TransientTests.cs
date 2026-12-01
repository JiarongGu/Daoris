using Daoris.Agents.Tests;
using Daoris.Copies;
using Daoris.Delivery;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A provider failure that passes: the same conversation again after 1, 2, 4, 8 and 16 minutes, the owner never asked for it.</summary>
[Trait("Category", "Process")]
public class TransientTests
{
    static CancellationToken Bound => World.Bound;

    [Fact]
    public void The_waits_are_1_2_4_8_and_16_minutes_then_none()
    {
        Assert.Equal([1, 2, 4, 8, 16], Enumerable.Range(0, 5).Select(made => Decider.RetryDelay(made)!.Value.TotalMinutes));
        Assert.Null(Decider.RetryDelay(5));
    }

    [Fact]
    public async Task A_part_that_ends_transient_is_retried_in_the_same_conversation_at_the_look_after_1_then_2_minutes_the_held_word_goes_with_it_and_nobody_is_asked()
    {
        using var world = new World();
        var line = await world.Start("Add w", "stub:overloaded");   // the first turn meets the provider's failure
        await world.Until(line, f => f.OfType<Retrying>().Any(), "the transient end and its first wait");
        await world.Lines.SayAsync(line, "remember the second file stub:overloaded", Level.Ordinary, "owner", Bound);   // held; the try that carries it fails once more
        Assert.Equal(RowState.Waiting, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "line")).State);

        async Task<int> Parts(TimeSpan later)
        {
            world.Clock.Now += later;
            await world.Lines.LookAsync(Bound);
            return world.Facts(line).OfType<PartOpened>().Count();
        }
        Assert.Equal(1, await Parts(TimeSpan.FromSeconds(59)));   // not before the minute
        Assert.Equal(2, await Parts(TimeSpan.FromSeconds(2)));
        await world.Until(line, f => f.OfType<Retrying>().Count() == 2, "the word's try failing too, and its wait");
        Assert.Equal(2, await Parts(TimeSpan.FromMinutes(1)));   // the second wait is two minutes
        Assert.Equal(3, await Parts(TimeSpan.FromSeconds(61)));
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the turn that answers");

        var facts = world.Facts(line);
        var parts = facts.OfType<PartOpened>().ToList();
        Assert.Equal(["start", "transient", "transient"], parts.Select(p => p.Why));
        Assert.Single(parts.Select(p => p.Conversation).Distinct());
        Assert.Single(facts.OfType<Delivered>(), d => d.Word == 1);   // the held word was delivered, once
        Assert.Empty(facts.OfType<OwnerAsked>());
        Assert.Empty(world.Supervision.Asked);
        Assert.NotEqual(RowState.NeedsYou, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "line")).State);
    }

    /// <summary>A line that failed transient and is waiting its first try, then the host ending (what a crash leaves) and starting again.</summary>
    static async Task<LineId> FailedAndReopened(World world, string brief, Action<Daoris.Kernel.FactLog<LineFact>>? tamper = null)
    {
        var line = await world.Start("Add w", brief);
        await world.Until(line, f => f.OfType<Retrying>().Any(), "the transient end and its first wait");
        tamper?.Invoke(new Daoris.Kernel.FactLog<LineFact>(Path.Combine(world.Scratch.Sub("lines-state"), "lines"), line.Value, world.Clock));
        world.Reopen();
        return line;
    }

    static async Task LookAfter(World world, TimeSpan later)
    {
        world.Clock.Now += later;
        await world.Lines.LookAsync(Bound);
    }

    [Fact]
    public async Task A_retry_due_is_read_from_the_part_that_ended_not_from_the_wait_so_a_fact_that_cleared_the_wait_and_a_restart_do_not_lose_it()
    {
        using var world = new World();
        var line = await FailedAndReopened(world, "stub:overloaded", log => log.Append(new Waits("fault:something else")));   // the wait is overwritten, as a Sending or a fault does

        await LookAfter(world, TimeSpan.FromSeconds(61));
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the try after the restart");

        Assert.Equal("transient", world.Facts(line).OfType<PartOpened>().Last().Why);
    }

    [Fact]
    public async Task A_part_that_ended_transient_with_no_conversation_is_retried_as_a_briefed_part_and_told_the_failure()
    {
        using var world = new World();
        var quest = await world.Quest("Add b", "Only think about it.");
        await world.Work.TakeAsync(quest, "lines", Bound);
        var run = await world.Delivery.StartAsync(World.Id, quest.Value, quest.Value, Bound);
        var taken = world.RunFacts(run).OfType<Taken>().Single();
        var copy = new CopyLease(taken.CopyId, World.Id, quest.Value, taken.CopyPath);
        var log = new Daoris.Kernel.FactLog<LineFact>(Path.Combine(world.Scratch.Sub("lines-state"), "lines"), quest.Value, world.Clock);
        log.Append(new Started(quest.Value, World.Id.Value, run.Value, quest.Value, "Add b", "Only think about it.", "Add a file.", await world.Copies.HeadOfAsync(copy, Bound), copy.Id, copy.Path, "stub"));
        log.Append(new PartOpened(1, "stub", "a", world.A.Value, "", "start"));   // the session never opened: no conversation
        log.Append(new PartEnded(1, "Transient", "API Error: 529 overloaded_error"));
        log.Append(new Retrying(1, 1, world.Clock.Now.AddMinutes(1)));
        world.Reopen();
        var line = new LineId(quest.Value);

        await LookAfter(world, TimeSpan.FromSeconds(61));
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the briefed part's turn");

        var opened = world.Facts(line).OfType<PartOpened>().Last();
        Assert.Equal(("transient", 2), (opened.Why, opened.Part));
        Assert.NotEqual("", opened.Conversation);
        var told = world.Facts(line).OfType<TurnEnded>().First().Last;
        Assert.Contains("not your memory", told);
        Assert.Contains("529", told);
    }

    [Fact]
    public async Task A_hand_over_asked_during_the_wait_goes_ahead_at_the_try()
    {
        using var world = new World();
        var line = await FailedAndReopened(world, "stub:overloaded");
        await world.Lines.HandOverAsync(line, TestAgents.StubQuiet, "owner", Bound);

        await LookAfter(world, TimeSpan.FromSeconds(61));
        await world.Until(line, f => f.OfType<PartOpened>().Count() == 2, "the part after the wait");

        Assert.Equal("stub-quiet", world.Facts(line).OfType<PartOpened>().Last().Agent);
    }

    [Fact]
    public async Task A_try_whose_open_fails_is_tried_again_for_its_own_reason_and_never_told_the_limit_lifted()
    {
        using var world = new World();
        var line = await FailedAndReopened(world, "stub:overloaded");
        world.Flaky.Fail = 1;
        await LookAfter(world, TimeSpan.FromSeconds(61));
        await world.Until(line, f => f.OfType<MoveFailed>().Any(), "the failed open");

        await LookAfter(world, TimeSpan.FromMinutes(2));
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the turn after the second try");

        Assert.Equal("transient", world.Facts(line).OfType<PartOpened>().Last().Why);
        var told = world.Facts(line).OfType<TurnEnded>().First().Last;
        Assert.DoesNotContain("limit on your account", told);
        Assert.Contains("529", told);
    }

    /// <summary>Spends the five tries: each wait comes, its try fails again.</summary>
    static async Task SpendAsync(World world, LineId line)
    {
        foreach (var minutes in new[] { 1, 2, 4, 8, 16 })
        {
            var ended = world.Facts(line).OfType<PartEnded>().Count(e => e.How == "Transient");
            await LookAfter(world, TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(1));
            await world.Until(line, f => f.OfType<PartEnded>().Count(e => e.How == "Transient") > ended, "the try ending again");
            await world.Until(line, f => f.Last() is Retrying or Asked or Waits { Why: "ended:Transient" }, "its Retrying, or the spent wait");
        }
    }

    [Fact]
    public async Task Once_the_five_tries_are_spent_the_build_supervisor_is_asked_once_the_row_needs_the_owner_where_nobody_supervises_and_a_second_spent_episode_asks_again()
    {
        using var world = new World();
        var down = Path.Combine(world.StubHome, "provider-down");
        File.WriteAllText(down, "");   // the provider fails every request until the file is gone
        var line = await world.Start("Add w", "Only think about it.");
        await world.Until(line, f => f.OfType<Retrying>().Any(), "the first wait");
        await SpendAsync(world, line);
        await world.Until(line, f => f.OfType<Asked>().Any(), "the ask");
        await world.Lines.LookAsync(Bound);
        await world.Lines.LookAsync(Bound);

        Assert.Equal(5, world.Facts(line).OfType<Retrying>().Count());
        Assert.Equal([("build", line)], world.Supervision.Asked);
        Assert.Equal(RowState.NeedsYou, (await World.RowWhere(world.Lines.Rows, r => r.Kind == "line")).State);

        File.Delete(down);   // the provider is back: a word goes ahead of the spent wait, and its turn ends well
        await world.Lines.SayAsync(line, "go on", Level.Ordinary, "owner", Bound);
        await world.Lines.LookAsync(Bound);
        await world.Until(line, f => f.OfType<TurnEnded>().Any(), "the turn that ends the episode");
        File.WriteAllText(down, "");
        await world.Lines.SayAsync(line, "and again", Level.Ordinary, "owner", Bound);
        await world.Until(line, f => f.OfType<Retrying>().Count() > 5, "the second episode");
        await SpendAsync(world, line);
        await world.Until(line, f => f.OfType<Asked>().Count(a => a.Role == "transient") == 2, "the second episode asking again");
        Assert.Equal(2, world.Supervision.Asked.Count);
    }
}
