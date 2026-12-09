using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The group every implementation shares, on a place of the test's own.</summary>
public sealed class GroupTests
{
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

    sealed class CountingPlace : IGroupPlace
    {
        public int Opened { get; private set; }

        public StartResult Start(StartSpec spec) => throw new NotSupportedException();
        public IGroupPlace Open()
        {
            Opened++;
            return new CountingPlace();
        }
        public Usage Measure() => default;
        public Caps Cap(Caps caps) => caps;
        public event Action<CapReached>? Reached { add { } remove { } }
        public void Dispose() { }
    }

    [Fact]
    public async Task A_group_opened_in_one_that_ended_takes_no_place_of_the_system_and_refuses_all()
    {
        var place = new CountingPlace();
        var group = new Group(place);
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
        var group = new Group(place);
        await Assert.ThrowsAsync<IOException>(() => group.DisposeAsync().AsTask());
        Assert.True(place.Released);
        Assert.ThrowsAny<Exception>(() => group.Measure());   // it has no reading to give
    }
}
