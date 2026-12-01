using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Lines.Tests;

/// <summary>A provider failure that passes: the same conversation again after 1, 2, 4, 8 and 16 minutes, the owner never asked for it.</summary>
[Trait("Category", "Process")]
public class TransientTests
{
    static CancellationToken Bound => World.Bound;

    [Fact]
    public void The_waits_are_1_2_4_8_and_16_minutes_then_none_and_a_turn_that_ends_ends_the_count()
    {
        Assert.Equal([1, 2, 4, 8, 16], Enumerable.Range(0, 5).Select(made => Decider.RetryDelay(made)!.Value.TotalMinutes));
        Assert.Null(Decider.RetryDelay(5));

        var at = DateTimeOffset.UnixEpoch;
        var started = new Started("q", "r", "run", "q", "T", "B", "A", "base", "c", "p", "stub");
        LineState Of(params LineFact[] facts) => LineState.Of(facts.Select(f => (at, f)).Prepend((at, (LineFact)started)));
        var opened = new PartOpened(1, "stub", "a", "a-id", "conv", "start");
        var failing = Of(opened, new PartEnded(1, "Transient"), new Retrying(1, 1, at.AddMinutes(1)));
        Assert.Equal((1, Line.RetryWait, at.AddMinutes(1)), (failing.Tries, failing.Waits, failing.RetryAt));
        var answered = Of(opened, new PartEnded(1, "Transient"), new Retrying(1, 1, at.AddMinutes(1)), new PartOpened(2, "stub", "a", "a-id", "conv", "transient"), new TurnEnded(2, "ok"));
        Assert.Equal((0, null), (answered.Tries, answered.RetryAt));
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
}
