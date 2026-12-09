using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The one stop every implementation runs, on a clock the case moves: each step at its time and not a tick before.</summary>
public sealed class StoppingTests
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(20);
    static readonly TimeSpan Tick = TimeSpan.FromTicks(1);

    /// <summary>One tree's steps, each written down with the clock's time when it is taken; the tree ends when the case says.</summary>
    sealed class Tree(ManualClock clock)
    {
        public readonly TaskCompletionSource<Exit> Ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Signalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Killed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly List<(string, TimeSpan)> taken = [];

        public Stopping.Steps Steps => new(Ended.Task, () => Take("input"), () => { Take("signal"); Signalled.TrySetResult(); }, () => { Take("kill"); Killed.TrySetResult(); });

        public (string, TimeSpan)[] Taken
        {
            get
            {
                lock (taken) return [.. taken];
            }
        }

        void Take(string step)
        {
            lock (taken) taken.Add((step, TimeSpan.FromTicks(clock.GetTimestamp())));
        }
    }

    [Theory]
    [InlineData(8000, 1000)]
    [InlineData(4000, 1000)]
    [InlineData(2000, 500)]
    [InlineData(400, 100)]
    public async Task The_input_ends_at_once_the_signal_comes_a_quarter_of_the_grace_later_at_most_a_second_and_the_kill_at_the_grace(int graceMs, int signalMs)
    {
        var (clock, grace, signal) = (new ManualClock(), TimeSpan.FromMilliseconds(graceMs), TimeSpan.FromMilliseconds(signalMs));
        var tree = new Tree(clock);
        var stop = Stopping.Within(tree.Steps, grace, clock);
        Assert.Equal([signal], clock.Waiting);
        clock.Advance(signal - Tick);
        Assert.Equal([("input", TimeSpan.Zero)], tree.Taken);   // not a tick early
        var killAt = clock.NextSet();
        clock.Advance(Tick);
        await tree.Signalled.Task.WaitAsync(Bound);
        Assert.Equal(grace, await killAt.WaitAsync(Bound));
        clock.Advance(grace - signal - Tick);
        Assert.Equal([("input", TimeSpan.Zero), ("signal", signal)], tree.Taken);
        clock.Advance(Tick);
        await tree.Killed.Task.WaitAsync(Bound);
        tree.Ended.SetResult(new Exit(ExitKind.Killed, 1));
        Assert.Equal(new Exit(ExitKind.Killed, 1), await stop.WaitAsync(Bound));
        Assert.Equal([("input", TimeSpan.Zero), ("signal", signal), ("kill", grace)], tree.Taken);
    }

    [Fact]
    public async Task A_tree_that_ends_at_its_input_s_end_is_sent_no_signal_and_not_killed()
    {
        var clock = new ManualClock();
        var tree = new Tree(clock);
        var stop = Stopping.Within(tree.Steps, TimeSpan.FromSeconds(4), clock);
        tree.Ended.SetResult(new Exit(ExitKind.Stopped, 3));
        Assert.Equal(new Exit(ExitKind.Stopped, 3), await stop.WaitAsync(Bound));
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal([("input", TimeSpan.Zero)], tree.Taken);
    }

    [Fact]
    public async Task A_tree_that_ends_after_the_signal_is_not_killed_and_its_stop_ends_then()
    {
        var clock = new ManualClock();
        var tree = new Tree(clock);
        var stop = Stopping.Within(tree.Steps, TimeSpan.FromSeconds(4), clock);
        clock.Advance(TimeSpan.FromSeconds(1));
        await tree.Signalled.Task.WaitAsync(Bound);
        tree.Ended.SetResult(new Exit(ExitKind.Stopped, 42));
        Assert.Equal(new Exit(ExitKind.Stopped, 42), await stop.WaitAsync(Bound));   // before the grace: no time has passed since
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal([("input", TimeSpan.Zero), ("signal", TimeSpan.FromSeconds(1))], tree.Taken);
    }

    [Fact]
    public async Task No_grace_kills_at_once_and_a_tree_already_ended_is_left_as_it_is()
    {
        var clock = new ManualClock();
        var hurried = new Tree(clock);
        var stop = Stopping.Within(hurried.Steps, TimeSpan.Zero, clock);
        Assert.Equal([("kill", TimeSpan.Zero)], hurried.Taken);
        hurried.Ended.SetResult(new Exit(ExitKind.Killed, 1));
        await stop.WaitAsync(Bound);
        var ended = new Tree(clock);
        ended.Ended.SetResult(new Exit(ExitKind.Finished, 7));
        Assert.Equal(new Exit(ExitKind.Finished, 7), await Stopping.Within(ended.Steps, TimeSpan.FromSeconds(4), clock).WaitAsync(Bound));
        Assert.Empty(ended.Taken);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(86_400_001)]
    public void A_grace_below_zero_or_beyond_a_day_is_refused_before_any_step(int graceMs)
    {
        var clock = new ManualClock();
        var tree = new Tree(clock);
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = Stopping.Within(tree.Steps, TimeSpan.FromMilliseconds(graceMs), clock); });   // at the call, not in its task
        Assert.Empty(tree.Taken);
    }
}
