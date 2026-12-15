using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The group every implementation shares, on a place of the test's own.</summary>
public sealed class GroupTests
{
    static readonly IProcesses Origin = new FakeProcesses(new MemoryFiles());   // the processes a group answers for
    static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);
    readonly FakeClock clock = new();

    sealed class SkewedTimer(FakeClock time, bool early) : TimeProvider
    {
        public override long TimestampFrequency => time.TimestampFrequency;
        public override long GetTimestamp() => time.GetTimestamp();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period)
        {
            if (early) return time.CreateTimer(callback, state, due - TimeSpan.FromTicks(1), period);
            time.Now += due;
            return time.CreateTimer(callback, state, due, period);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Group_expiry_during_arming_or_a_tick_early_always_reports_timeout(bool early)
    {
        var deadline = new GroupDeadline(new SkewedTimer(clock, early));
        var waiting = deadline.WaitAsync(new TaskCompletionSource().Task);
        if (early) clock.Now = clock.NextDue!.Value;
        using var until = new CancellationTokenSource(Bound);
        await Assert.ThrowsAsync<TimeoutException>(() => waiting.WaitAsync(until.Token));
        Assert.Null(clock.NextDue);
    }

    async Task AdvancePoll(int milliseconds)
    {
        using var until = new CancellationTokenSource(Bound);
        var at = clock.Now.AddMilliseconds(milliseconds);
        await clock.UntilWaiting(at, until.Token);
        clock.Now = at;
    }
    static readonly StartSpec Any = new("any", [], new Dictionary<string, string>(), FilePath.Parse("C:/any"));

    /// <summary>A place that counts the places opened in it and writes in a log shared with them the order they are released
    /// in; it starts the trees it is given, in turn.</summary>
    sealed class CountingPlace(string name = "outer", List<string>? log = null) : IGroupPlace
    {
        readonly List<string> log = log ?? [];
        public List<CountingPlace> Inner { get; } = [];
        public int Opened => Inner.Count;
        public bool Released { get; private set; }
        public List<string> Log => log;
        public Queue<ITree> Starts { get; init; } = [];
        public Func<int> Active { get; set; } = () => 0;
        public bool ExitsPending { get; set; }
        public Func<Task> Flush { get; init; } = () => Task.CompletedTask;
        public Task FlushAsync() => Flush();
        public Func<bool>? Seal { get; init; }
        public bool TrySeal() => Seal?.Invoke() ?? !ExitsPending;
        public Action? OnRelease { get; set; }
        public Action<IReadOnlyList<ITree>>? OnTerminate { get; set; }
        public void Terminate(IReadOnlyList<ITree> roots)
        {
            if (OnTerminate is not null) OnTerminate(roots);
            else Group.KillTrees(roots);
        }

        public StartResult Start(StartSpec spec) => new StartResult.Started(Starts.TryDequeue(out var tree) ? tree : throw new NotSupportedException());
        public IGroupPlace Open()
        {
            var inner = new CountingPlace($"{name}/{Inner.Count}", log);
            Inner.Add(inner);
            return inner;
        }
        public Usage Measure() => Released ? throw new ObjectDisposedException("place") : new(0, 0, default, Active());
        public Caps Cap(Caps caps) => Released ? throw new ObjectDisposedException("place") : caps;
        public event Action<CapReached>? Reached { add { } remove { } }
        public void Dispose()
        {
            Released = true;
            OnRelease?.Invoke();
            lock (log) log.Add(name);   // siblings can drain together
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
        public Usage Measure() => default;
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
        public void RequestStop() { }
        public ValueTask DisposeAsync() => default;
    }

    [Fact]
    public async Task A_group_opened_in_one_that_ended_takes_no_place_of_the_system_and_refuses_all()
    {
        var place = new CountingPlace();
        var group = new Group(place, Origin, clock);
        await group.DisposeAsync();
        var late = group.OpenGroup();
        Assert.Equal(0, place.Opened);
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(late.Start(Any)).Why);
        Assert.Throws<ObjectDisposedException>(() => late.Cap(new Caps(Processes: 1)));
        Assert.Equal(default, late.Measure());
        await late.DisposeAsync();
    }

    [Fact]
    public async Task A_failed_reading_keeps_the_group_for_a_fresh_check_even_when_ending_its_outer_group()
    {
        var place = new CountingPlace();
        var group = new Group(place, Origin, clock);
        group.OpenGroup();
        var inner = Assert.Single(place.Inner);
        inner.Active = () => throw new IOException("the system refused the reading");
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.Empty(place.Log);
        inner.Active = () => 0;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(["outer/0", "outer"], place.Log);
    }

    [Fact]
    public async Task A_group_rechecks_the_place_after_root_exit_until_the_last_process_is_gone()
    {
        var tree = new TestTree();
        var readings = 0;
        var place = new CountingPlace { Starts = new([tree]) };
        place.Active = () =>
        {
            readings++;
            place.ExitsPending = readings is 2 or 3;   // still pending after the first flush
            return readings == 1 ? 1 : 0;
        };
        var group = new Group(place, Origin, clock);
        group.Start(Any);
        var ending = group.DisposeAsync().AsTask();
        await AdvancePoll(1);
        await AdvancePoll(2);
        await ending.WaitAsync(Bound);
        Assert.True(tree.Exited.IsCompleted);
        Assert.Equal(0, group.Measure().Processes);
        Assert.False(place.ExitsPending);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_zero_count_waits_for_queued_joins_before_the_final_reading()
    {
        var flushed = false;
        var place = new CountingPlace
        {
            Flush = () => { flushed = true; return Task.CompletedTask; },
            Active = () => flushed ? throw new IOException("final reading refused") : 0,
        };
        var group = new Group(place, Origin, clock);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.False(place.Released);
        place.Active = () => 0;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
    }

    [Fact]
    public async Task A_join_at_release_keeps_the_place_until_the_exit_signals()
    {
        var attempts = 0;
        var place = new CountingPlace { Seal = () => ++attempts > 1 };
        var ending = new Group(place, Origin, clock).DisposeAsync().AsTask();
        await AdvancePoll(1);
        await ending.WaitAsync(Bound);
        Assert.True(attempts > 1);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_group_that_stays_occupied_fails_closed_and_can_be_ended_again()
    {
        var place = new CountingPlace { Active = () => 1 };
        var group = new Group(place, Origin, clock);
        using var until = new CancellationTokenSource(Bound);
        var ending = group.DisposeAsync().AsTask();
        await clock.UntilWaiting(clock.Now.AddMilliseconds(1), until.Token);
        clock.Now += TimeSpan.FromSeconds(1);
        await Assert.ThrowsAsync<TimeoutException>(() => ending.WaitAsync(until.Token));
        Assert.False(place.Released);
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(group.Start(Any)).Why);
        place.Active = () => 0;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_retry_waits_out_a_timed_out_kill_then_checks_again()
    {
        using var until = new CancellationTokenSource(Bound);
        var killing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var place = new CountingPlace { OnTerminate = _ => { killing.TrySetResult(); resume.Task.Wait(until.Token); } };
        var group = new Group(place, Origin, clock);
        var first = group.EndAsync(new GroupDeadline(clock));
        await killing.Task.WaitAsync(until.Token);
        clock.Now += TimeSpan.FromSeconds(1);
        await Assert.ThrowsAsync<TimeoutException>(() => first.WaitAsync(until.Token));
        var retry = group.EndAsync(new GroupDeadline(clock));
        resume.SetResult();
        await retry.WaitAsync(until.Token);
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
        }, Origin, clock);
        group.Start(Any);
        var ending = group.DisposeAsync().AsTask();
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(group.Start(Any)).Why);
        using var until = new CancellationTokenSource(Bound);
        await killed.Task.WaitAsync(until.Token);
        clock.Now += TimeSpan.FromSeconds(1);
        await Assert.ThrowsAsync<TimeoutException>(() => ending.WaitAsync(until.Token));
        tree.Held = false;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(tree.Exited.IsCompleted);
    }

    [Fact]
    public async Task Every_end_terminates_the_whole_place_even_without_a_live_root()
    {
        var attempts = 0;
        var place = new CountingPlace { OnTerminate = _ =>
        {
            if (++attempts == 1) throw new IOException("job termination failed");
        } };
        var group = new Group(place, Origin, clock);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.False(place.Released);
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task A_retry_after_release_threw_uses_the_verified_reading_of_the_closed_place()
    {
        var place = new CountingPlace { OnRelease = () => throw new IOException("release failed") };
        var group = new Group(place, Origin, clock);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask().WaitAsync(Bound));
        place.OnRelease = null;
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.Equal(default, group.Measure());
        Assert.Single(place.Log);
    }

    [Fact]
    public async Task The_kill_and_nested_release_share_one_deadline_even_when_both_succeed()
    {
        var place = new CountingPlace { OnTerminate = _ => clock.Now += TimeSpan.FromMilliseconds(600) };
        IGroup group = new Group(place, Origin, clock);
        group.OpenGroup();
        var inner = Assert.Single(place.Inner);
        inner.OnRelease = () => clock.Now += TimeSpan.FromMilliseconds(600);
        using var until = new CancellationTokenSource(Bound);
        await Assert.ThrowsAsync<TimeoutException>(() => group.DisposeAsync().AsTask().WaitAsync(until.Token));
        Assert.True(inner.Released);
        Assert.False(place.Released);
        await group.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(place.Released);
    }

    [Fact]
    public async Task A_group_s_end_ends_the_groups_inside_it_and_their_places()
    {
        var place = new CountingPlace();
        var outer = new Group(place, Origin, clock);
        var inner = outer.OpenGroup();
        var innermost = inner.OpenGroup();
        outer.OpenGroup();   // a sibling of the inner one
        await outer.DisposeAsync();
        Assert.Equal(["outer", "outer/0", "outer/0/0", "outer/1"], place.Log.Order(StringComparer.Ordinal));   // each released once
        Assert.Equal("outer", place.Log[^1]);   // every place inside goes before the one around it
        Assert.True(place.Log.IndexOf("outer/0/0") < place.Log.IndexOf("outer/0"));
        Assert.Throws<ObjectDisposedException>(() => inner.Cap(new Caps(Processes: 1)));
        inner.OpenGroup();
        Assert.Single(place.Inner[0].Inner);   // a group opened in an ended one takes no place of the system's
        Assert.Equal(default, innermost.Measure());
    }

    [Fact]
    public async Task A_group_retries_a_failed_kill_and_releases_its_place_only_once_the_program_ends()
    {
        var refused = new TestTree(throws: true);
        var other = new TestTree();
        var place = new CountingPlace { Starts = new([refused, other]) };
        var outer = new Group(place, Origin, clock);
        outer.OpenGroup();
        for (var i = 0; i < 2; i++) Assert.IsType<StartResult.Started>(outer.Start(Any));
        await Assert.ThrowsAsync<InvalidOperationException>(() => outer.DisposeAsync().AsTask().WaitAsync(Bound));
        Assert.True(other.Killed);   // each program is killed though another's kill failed
        Assert.False(place.Released);
        await outer.DisposeAsync().AsTask().WaitAsync(Bound);
        Assert.True(refused.Killed);
        Assert.True(place.Released && place.Inner[0].Released);
    }
}
