using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

public class FactLogAndLeasesTests
{
    static CancellationToken Bound() => new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token;

    [Fact]
    public void The_fact_log_folds_back_what_was_appended_across_a_restart()
    {
        using var dir = new Scratch();
        var first = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.Equal(1, first.Append("made"));
        Assert.Equal(2, first.Append("leased"));

        var again = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.Equal(3, again.Append("freed"));
        Assert.Equal("made,leased,freed", again.Fold("", (s, f) => s.Length == 0 ? f : s + "," + f));
        Assert.Equal(["freed"], again.Read(after: 2).Select(e => e.Fact));
    }

    [Fact]
    public async Task A_second_take_waits_in_place_until_the_first_is_released()
    {
        using var dir = new Scratch();
        var leases = new Leases(new FileStore(dir.Path), new FakeClock());
        var first = await leases.TakeAsync("git", 1, "a", "first", Bound());
        var second = leases.TakeAsync("git", 1, "b", "second", Bound());
        var third = leases.TakeAsync("git", 1, "c", "third", Bound());
        while (leases.Of("git").Count < 3) await Task.Delay(10);

        Assert.Equal(3, leases.Of("git").Count);
        Assert.Equal(1, leases.Of("git").Single(v => v.Holder == "b").Place);
        Assert.False(second.IsCompleted);

        await first.DisposeAsync();
        await using var got = await second;
        Assert.False(third.IsCompleted);
        Assert.Equal("b", got.Holder);
        Assert.Equal(1, leases.Of("git").Single(v => v.Holder == "c").Place);
    }

    [Fact]
    public async Task A_lease_whose_holder_process_is_gone_is_freed_at_the_next_take()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        var gone = new Leases.Entry("dead", "ghost", "left behind", new FakeClock().Now, int.MaxValue - 7, DateTimeOffset.UnixEpoch, true);
        store.Write("lease-git", new Leases.Queue([gone]));

        await using var lease = await new Leases(store, new FakeClock()).TakeAsync("git", 1, "me", "now", Bound());
        Assert.Equal(["me"], new Leases(store, new FakeClock()).Of("git").Select(v => v.Holder));
    }
}
