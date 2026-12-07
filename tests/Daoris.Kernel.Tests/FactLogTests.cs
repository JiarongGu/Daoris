using Daoris.Kernel;
using Xunit;

namespace Daoris.Kernel.Tests;

public class FactLogTests
{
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
    public void A_fact_appended_with_a_stamp_is_kept_at_that_moment_and_the_log_says_whether_it_holds_a_file()
    {
        using var dir = new Scratch();
        var log = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.False(log.Exists);
        var stamp = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        log.Append("whole", at: stamp);

        Assert.Equal((true, stamp), (log.Exists, log.Read().Single().At));
    }

    [Fact]
    public void An_append_after_a_torn_tail_is_kept()
    {
        using var dir = new Scratch();
        new FactLog<string>(dir.Path, "repo", new FakeClock()).Append("whole");
        File.AppendAllText(Path.Combine(dir.Path, "repo.jsonl"), "{\"seq\":2,\"at\":\"2026");

        var log = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.Equal(["whole"], log.Read().Select(e => e.Fact));
        Assert.Equal(2, log.Append("after"));
        var again = new FactLog<string>(dir.Path, "repo", new FakeClock());
        Assert.Equal(["whole", "after"], again.Read().Select(e => e.Fact));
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
