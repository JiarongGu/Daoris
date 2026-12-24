using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The group every implementation shares, on a place of the test's own.</summary>
public sealed class GroupTests
{
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);
    readonly FakeClock clock = new();

    sealed class ExpiringClock(FakeClock time) : TimeProvider
    {
        public override long TimestampFrequency => time.TimestampFrequency;
        public override long GetTimestamp() => time.GetTimestamp();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period)
        {
            time.Now += due;
            return time.CreateTimer(callback, state, due, period);
        }
    }

    [Fact]
    public async Task A_deadline_that_expires_during_arming_needs_no_second_tick()
    {
        using var until = new CancellationTokenSource(Bound);
        var deadline = new GroupDeadline(new ExpiringClock(clock));
        await Assert.ThrowsAsync<TimeoutException>(() => deadline.WaitAsync(new TaskCompletionSource().Task).WaitAsync(until.Token));
    }

    static readonly StartSpec Any = new("any", [], new Dictionary<string, string>(), FilePath.Parse("C:/work"));

    /// <summary>A place that starts the trees it is given, in turn, and refuses a reading once released.</summary>
    sealed class CountingPlace : IGroupPlace
    {
        public int Releases { get; private set; }
        public bool Released => Releases > 0;
        public Queue<ITree> Starts { get; init; } = [];
        public Func<int> Active { get; set; } = () => 0;
        public bool ExitsPending { get; set; }
        public Func<Task> Flush { get; set; } = () => Task.CompletedTask;
        public Task FlushAsync() => Flush();
        public bool TrySeal() => !ExitsPending;
        public Action? OnRelease { get; set; }
        public Action<IReadOnlyList<ITree>>? OnTerminate { get; set; }
        public void Terminate(IReadOnlyList<ITree> roots)
        {
            if (OnTerminate is not null) OnTerminate(roots);
            else Group.KillTrees(roots);
        }

        public StartResult Start(StartSpec spec) => new StartResult.Started(Starts.TryDequeue(out var tree) ? tree : throw new NotSupportedException());
        public Usage Measure() => Released ? throw new ObjectDisposedException("place") : new(0, 0, default, Active());
        public void Dispose()
        {
            Releases++;
            OnRelease?.Invoke();
        }
    }

    /// <summary>A kill can throw once, or leave the root waiting for the system.</summary>
    sealed class TestTree(bool throws = false) : ITree
    {
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Killed { get; private set; }
        public bool Held { get; set; }
        public int Id => 1;
        public Stream Input => Stream.Null;
        public Stream Output => Stream.Null;
        public Stream Error => Stream.Null;
        public Task<Exit> Exited => exited.Task;
        public void Kill()
        {
            if (throws)
            {
                throws = false;
                throw new InvalidOperationException("the program's kill failed");
            }
            Killed = true;
            if (!Held) exited.TrySetResult(new Exit(ExitKind.Killed, 1));
        }
        public bool RequestStop() => false;
        public ValueTask DisposeAsync() => default;
    }

    [Fact]
    public async Task A_failed_final_reading_after_the_join_flush_keeps_the_place_for_retry()
    {
        var place = new CountingPlace();
        var group = new Group(place, clock);
        var flushed = false;
        place.Flush = () => { flushed = true; return Task.CompletedTask; };
        place.Active = () => flushed ? throw new IOException("final reading refused") : 0;
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.False(place.Released);
        place.Active = () => 0;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(place.Released);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_live_process_or_an_unsignalled_exit_prevents_release_until_retry(bool pendingExit)
    {
        var place = new CountingPlace { Active = () => pendingExit ? 0 : 1, ExitsPending = pendingExit };
        var group = new Group(place, clock);
        using var until = new CancellationTokenSource(Bound);
        var ending = group.DisposeAsync().AsTask();
        await clock.UntilWaiting(clock.Now.AddMilliseconds(1), until.Token);
        clock.Now += GroupDeadline.Span;
        await Assert.ThrowsAsync<TimeoutException>(() => ending.WaitAsync(until.Token));
        Assert.False(place.Released);
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(group.Start(Any)).Why);
        place.Active = () => 0;
        place.ExitsPending = false;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task An_exit_signalling_before_the_deadline_lets_the_original_end_release_the_place()
    {
        var place = new CountingPlace { ExitsPending = true };
        using var until = new CancellationTokenSource(Bound);
        var ending = new Group(place, clock).DisposeAsync().AsTask();
        await clock.UntilWaiting(clock.Now.AddMilliseconds(1), until.Token);
        Assert.False(place.Released);
        place.ExitsPending = false;
        clock.Now = clock.NextDue!.Value;
        await ending.WaitAsync(until.Token);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_retry_waits_out_a_timed_out_kill_then_checks_again()
    {
        using var until = new CancellationTokenSource(Bound);
        var killing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        var attempts = 0;
        var place = new CountingPlace { OnTerminate = _ =>
        {
            if (Interlocked.Increment(ref attempts) != 1) return;
            killing.SetResult();
            resume.Wait(until.Token);
        } };
        var group = new Group(place, clock);
        var first = group.EndAsync(new GroupDeadline(clock));
        Task retry;
        try
        {
            await killing.Task.WaitAsync(until.Token);
            clock.Now += GroupDeadline.Span;
            await Assert.ThrowsAsync<TimeoutException>(() => first.WaitAsync(until.Token));
            retry = group.EndAsync(new GroupDeadline(clock));
            Assert.False(retry.IsCompleted);
        }
        finally { resume.Set(); }
        await retry.WaitAsync(until.Token);
        Assert.Equal(2, attempts);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_group_refuses_starts_while_ending_and_reports_a_root_that_never_exits()
    {
        var tree = new TestTree { Held = true };
        var killed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var group = new Group(new CountingPlace
        {
            Starts = new([tree]),
            OnTerminate = roots => { Group.KillTrees(roots); killed.TrySetResult(); },
        }, clock);
        group.Start(Any);
        var ending = group.DisposeAsync().AsTask();
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(group.Start(Any)).Why);
        using var until = new CancellationTokenSource(Bound);
        await killed.Task.WaitAsync(until.Token);
        clock.Now += GroupDeadline.Span;
        await Assert.ThrowsAsync<TimeoutException>(() => ending.WaitAsync(until.Token));
        tree.Held = false;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(tree.Exited.IsCompleted);
    }

    [Fact]
    public async Task A_killed_program_that_takes_seconds_to_give_its_memory_back_is_ended_by_the_one_end()
    {
        var tree = new TestTree { Held = true };
        var killed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var place = new CountingPlace
        {
            Starts = new([tree]),
            OnTerminate = roots => { Group.KillTrees(roots); killed.TrySetResult(); },
        };
        var group = new Group(place, clock);
        group.Start(Any);
        var ending = group.DisposeAsync().AsTask();
        await killed.Task.WaitAsync(Bound);
        clock.Now += TimeSpan.FromSeconds(4);   // about 20 GiB, as measured
        tree.Held = false;
        tree.Kill();
        await ending.WaitAsync(Bound);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task Every_end_terminates_the_whole_place_even_without_a_live_root()
    {
        var attempts = 0;
        var place = new CountingPlace { OnTerminate = _ =>
        {
            if (++attempts == 1) throw new IOException("job termination failed");
        } };
        var group = new Group(place, clock);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.False(place.Released);
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task A_retry_after_release_threw_uses_the_verified_reading_of_the_closed_place()
    {
        var place = new CountingPlace { OnRelease = () => throw new IOException("release failed") };
        var group = new Group(place, clock);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        place.OnRelease = null;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(default, group.Measure());
        Assert.Equal(2, place.Releases);
    }

    [Fact]
    public async Task The_kill_and_the_drain_share_one_deadline_even_when_both_succeed()
    {
        var place = new CountingPlace { OnTerminate = _ => clock.Now += GroupDeadline.Span * 0.6 };
        place.Flush = () => { clock.Now += GroupDeadline.Span * 0.6; return Task.CompletedTask; };
        IGroup group = new Group(place, clock);
        using var until = new CancellationTokenSource(Bound);
        await Assert.ThrowsAsync<TimeoutException>(() => group.DisposeAsync().AsTask().WaitAsync(until.Token));
        Assert.False(place.Released);
        place.Flush = () => Task.CompletedTask;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_group_retries_a_failed_kill_and_releases_its_place_only_once_the_program_ends()
    {
        var refused = new TestTree(throws: true);
        var other = new TestTree();
        var place = new CountingPlace { Starts = new([refused, other]) };
        var group = new Group(place, clock);
        for (var i = 0; i < 2; i++) Assert.IsType<StartResult.Started>(group.Start(Any));
        await Assert.ThrowsAsync<InvalidOperationException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.True(other.Killed);   // each program is killed though another's kill failed
        Assert.False(place.Released);
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(refused.Killed && place.Released);
    }
}
