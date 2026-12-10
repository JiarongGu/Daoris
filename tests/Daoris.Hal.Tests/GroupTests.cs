using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The group every implementation shares, on a place of the test's own.</summary>
public sealed class GroupTests
{
    static readonly IProcesses Origin = new FakeProcesses(new MemoryFiles());   // the processes a group answers for

    sealed class RefusingPlace : IGroupPlace
    {
        public bool Released { get; private set; }

        public StartResult Start(StartSpec spec) => throw new NotSupportedException();
        public IGroupPlace Open() => new RefusingPlace();
        public Usage Measure() => Released ? throw new ObjectDisposedException("place") : throw new IOException("the system refused the reading");
        public Caps Cap(Caps caps) => throw new NotSupportedException();
        public event Action<CapReached>? Reached { add { } remove { } }
        public void Dispose() => Released = true;
    }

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

        public StartResult Start(StartSpec spec) => new StartResult.Started(Starts.TryDequeue(out var tree) ? tree : throw new NotSupportedException());
        public IGroupPlace Open()
        {
            var inner = new CountingPlace($"{name}/{Inner.Count}", log);
            Inner.Add(inner);
            return inner;
        }
        public Usage Measure() => Released ? throw new ObjectDisposedException("place") : default;
        public Caps Cap(Caps caps) => Released ? throw new ObjectDisposedException("place") : caps;
        public event Action<CapReached>? Reached { add { } remove { } }
        public void Dispose()
        {
            Released = true;
            log.Add(name);
        }
    }

    /// <summary>A tree still running whose kill throws, as a stand-in program's cancellation callback may; or, killing, ends.</summary>
    sealed class ThrowingKill(bool throws = true) : ITree
    {
        readonly TaskCompletionSource<Exit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Killed { get; private set; }
        public int Id => 1;
        public Stream Input => Stream.Null;
        public Stream Output => Stream.Null;
        public Stream Error => Stream.Null;
        public Task<Exit> Exited => exited.Task;
        public Usage Measure() => default;
        public void Kill()
        {
            if (throws) throw new InvalidOperationException("the program's kill failed");
            Killed = true;
            exited.TrySetResult(new Exit(ExitKind.Killed, 1));
        }
        public void RequestStop() { }
        public Task<Exit> StopAsync(TimeSpan grace) => Exited;
        public ValueTask DisposeAsync() => default;
    }

    [Fact]
    public async Task A_group_opened_in_one_that_ended_takes_no_place_of_the_system_and_refuses_all()
    {
        var place = new CountingPlace();
        var group = new Group(place, Origin);
        await group.DisposeAsync();
        var late = group.OpenGroup();
        Assert.Equal(0, place.Opened);
        Assert.Equal(StartFailure.GroupEnded, Assert.IsType<StartResult.NotStarted>(late.Start(new StartSpec("any", [], new Dictionary<string, string>(), FilePath.Parse("C:/any")))).Why);
        Assert.Throws<ObjectDisposedException>(() => late.Cap(new Caps(Processes: 1)));
        Assert.Equal(default, late.Measure());
        await late.DisposeAsync();
    }

    [Fact]
    public async Task A_group_whose_last_reading_fails_is_still_released_and_tells_the_failure()
    {
        var place = new RefusingPlace();
        var group = new Group(place, Origin);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask());
        Assert.True(place.Released);
        Assert.Throws<InvalidOperationException>(() => group.Measure());   // it has no reading to give, and asks its released place for none
    }

    [Fact]
    public async Task A_group_s_end_ends_the_groups_inside_it_and_their_places()
    {
        var place = new CountingPlace();
        var outer = new Group(place, Origin);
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
    public async Task A_group_whose_program_s_kill_throws_still_releases_its_place_and_those_inside()
    {
        var other = new ThrowingKill(throws: false);
        var place = new CountingPlace { Starts = new([new ThrowingKill(), other]) };
        var outer = new Group(place, Origin);
        var inner = outer.OpenGroup();
        for (var i = 0; i < 2; i++) Assert.IsType<StartResult.Started>(outer.Start(new StartSpec("any", [], new Dictionary<string, string>(), FilePath.Parse("C:/any"))));
        await Assert.ThrowsAsync<InvalidOperationException>(() => outer.DisposeAsync().AsTask());
        Assert.True(other.Killed);   // each program is killed though another's kill failed
        Assert.True(place.Released && place.Inner[0].Released);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task A_grace_out_of_bounds_is_refused_by_a_group_with_nothing_running(int beyond)
    {
        await using var group = new Group(new CountingPlace(), Origin);
        var grace = beyond < 0 ? TimeSpan.FromTicks(-1) : Stopping.LongestGrace + TimeSpan.FromTicks(1);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => group.StopAsync(grace));
    }
}
