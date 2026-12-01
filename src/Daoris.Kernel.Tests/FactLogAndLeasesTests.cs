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
        var first = await leases.TakeAsync("git", 1, "a", "first", "t-a", Bound());
        var second = leases.TakeAsync("git", 1, "b", "second", "t-b", Bound());
        var third = leases.TakeAsync("git", 1, "c", "third", "t-c", Bound());
        while (leases.Of("git").Count < 3) await Task.Delay(10);

        Assert.Equal(3, leases.Of("git").Count);
        Assert.Equal(1, leases.Of("git").Single(v => v.Holder == "b").Place);
        Assert.False(second.IsCompleted);

        await first.DisposeAsync();
        var got = await second;
        Assert.False(third.IsCompleted);
        Assert.Equal("b", got.Holder);
        Assert.Equal(1, leases.Of("git").Single(v => v.Holder == "c").Place);

        await got.DisposeAsync();
        await using var last = await third;   // no waiter is left polling the folder when the scratch is removed
    }

    [Fact]
    public async Task A_lease_whose_holder_process_is_gone_is_freed_at_the_next_take()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        var gone = new Leases.Entry("dead", "ghost", "left behind", new FakeClock().Now, int.MaxValue - 7, DateTimeOffset.UnixEpoch, true, "gone");
        store.Write("lease-git", new Leases.Queue([gone]));

        await using var lease = await new Leases(store, new FakeClock()).TakeAsync("git", 1, "me", "now", "t-me", Bound());
        Assert.Equal(["me"], new Leases(store, new FakeClock()).Of("git").Select(v => v.Holder));
    }

    [Fact]
    public async Task A_waiter_whose_process_is_gone_is_swept_once_its_grace_has_passed()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        var clock = new FakeClock();
        var ghost = new Leases.Entry("w", "ghost", "waiting", clock.Now - TimeSpan.FromHours(1), int.MaxValue - 7, DateTimeOffset.UnixEpoch, false, "gone");
        store.Write("lease-git", new Leases.Queue([ghost]));

        await using var lease = await new Leases(store, clock).TakeAsync("git", 1, "me", "now", "t-me", Bound());
        Assert.Equal(["me"], new Leases(store, clock).Of("git").Select(v => v.Holder));
    }

    [Fact]
    public async Task A_restarted_caller_takes_back_only_the_wait_of_its_own_token()
    {
        using var dir = new Scratch();
        var store = new FileStore(dir.Path);
        var clock = new FakeClock();
        Leases.Entry Ghost(string id, string token, int minutes) =>
            new(id, "same", "same reason", clock.Now - TimeSpan.FromMinutes(minutes), int.MaxValue - 7, DateTimeOffset.UnixEpoch, false, token);
        store.Write("lease-git", new Leases.Queue([Ghost("a", "tok-a", 5), Ghost("b", "tok-b", 3)]));

        await using var lease = await new Leases(store, clock).TakeAsync("git", 1, "same", "same reason", "tok-b", Bound());
        var views = new Leases(store, clock).Of("git");
        Assert.Equal(clock.Now - TimeSpan.FromMinutes(3), views.Single(v => v.Place == 0).Since);
        Assert.Equal(clock.Now - TimeSpan.FromMinutes(5), views.Single(v => v.Place == 1).Since);
    }

    [Fact]
    public void An_append_after_a_torn_tail_is_kept_and_the_torn_line_is_reported()
    {
        using var dir = new Scratch();
        new FactLog<string>(dir.Path, "repo", new FakeClock()).Append("whole");
        File.AppendAllText(Path.Combine(dir.Path, "repo.jsonl"), "{\"seq\":2,\"at\":\"2026");

        var log = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.Equal(["whole"], log.Read().Select(e => e.Fact));
        Assert.Equal(2, log.Append("after"));
        var again = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.Equal(["whole", "after"], again.Read().Select(e => e.Fact));
        Assert.Equal([2L], again.Unreadable);   // the torn line, ended by the append, is reported at the next read
    }

    [Fact]
    public async Task Two_writers_on_one_stream_never_share_a_sequence()
    {
        using var dir = new Scratch();
        var a = new FactLog<int>(dir.Path, "repo", new FakeClock());
        var b = new FactLog<int>(dir.Path, "repo", new FakeClock());
        var seqs = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() => (i % 2 == 0 ? a : b).Append(i))));
        Assert.Equal(Enumerable.Range(1, 40).Select(i => (long)i), seqs.Order());
        Assert.Equal(40, a.Read().Count);
    }
}
