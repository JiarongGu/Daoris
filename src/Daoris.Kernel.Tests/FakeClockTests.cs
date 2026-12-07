using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The tests' one clock runs time as it passes: every timing test of the units leans on the order and the time its timers fire at.</summary>
public class FakeClockTests
{
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token;

    [Fact]
    public async Task A_move_fires_each_timer_at_its_own_due_time_in_due_order_so_work_due_first_beats_a_deadline_set_first()
    {
        var clock = new FakeClock();
        var start = clock.Now;
        var seen = new List<(string, DateTimeOffset)>();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10), clock);   // the deadline is set before the work it bounds
        deadline.Token.Register(() => seen.Add(("deadline", clock.Now)));
        var work = new TaskCompletionSource();
        using var working = clock.CreateTimer(_ => work.SetResult(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);   // the work ends five seconds on
        _ = work.Task.ContinueWith(_ => seen.Add(("work", clock.Now)), TaskContinuationOptions.ExecuteSynchronously);
        var bounded = work.Task.WaitAsync(deadline.Token);

        clock.Now += TimeSpan.FromSeconds(10);

        Assert.Equal([("work", start.AddSeconds(5)), ("deadline", start.AddSeconds(10))], seen);
        await bounded;   // the work ended first: the deadline did not cut it
    }

    [Fact]
    public void A_timer_a_callback_sets_within_the_move_fires_in_it_and_a_periodic_one_fires_once_for_each_period_passed()
    {
        var clock = new FakeClock();
        var start = clock.Now;
        var fired = new List<DateTimeOffset>();
        ITimer? next = null;
        using var first = clock.CreateTimer(_ => { fired.Add(clock.Now); next = clock.CreateTimer(_ => fired.Add(clock.Now), null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan); },
            null, TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        using var beat = clock.CreateTimer(_ => fired.Add(clock.Now), null, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(4));

        clock.Now += TimeSpan.FromSeconds(10);
        next?.Dispose();

        Assert.Equal([start.AddSeconds(2), start.AddSeconds(4), start.AddSeconds(5), start.AddSeconds(8)], fired);
        Assert.Equal(start.AddSeconds(10), clock.Now);
    }

    [Fact]
    public async Task Waiting_for_a_timer_waits_for_the_one_due_at_that_time_not_for_any_due_later()
    {
        var clock = new FakeClock();
        var at = clock.Now.AddSeconds(5);
        using var later = clock.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);

        var waiting = clock.UntilWaiting(at, Bound);
        Assert.False(waiting.IsCompleted);   // a timer due later is not the wait the test means to pass

        using var meant = clock.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
        await waiting;
    }
}
