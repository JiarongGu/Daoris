using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class StoreTests
{
    [Fact]
    public void What_the_core_changed_reads_back_as_the_same_state()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.SetAttrs(c, new { roles = new[] { "reviewer" } });
        b.Bind("team", c);
        b.Send(b.Tester, Verb(Kinds.AddressBind, new { name = "window", holder = b.Tester, observes = new { kind = "note@*" } }));
        b.Policy(Rule(Effect.Allow, "note@1", "*", new Test("msg.cmd", Op.Glob, Value.Of("git status*"))));
        var allowed = b.Send(a, new Message("note@1", "team", "s1") { Attrs = Attrs.None.With("cmd", "git status"), Key = "k" });
        var held = b.Send(a, new Message("note@1", "team", "s2"));
        var timer = b.Send(a, About(c, "note@1", "s3") with { Attrs = Attrs.None.With("cmd", "git status"), Due = b.Now.AddHours(1) });
        var about = b.Send(a, About(c, "note@1", "s4") with { Attrs = Attrs.None.With("cmd", "git status") });
        b.Step(new Command.GiveBack(c, b.Take(c, allowed.Seq), b.Now.AddMinutes(1)));

        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var s = State.From(store.Load());

        Assert.Equal(b.S.LastSeq, s.LastSeq);
        Assert.Equal(b.S.LastConsumer, s.LastConsumer);
        Assert.Equal(b.S.Consumers.Values.OrderBy(x => x.Id), s.Consumers.Values.OrderBy(x => x.Id));
        Assert.Equal(b.S.Addresses["window"], s.Addresses["window"]);
        Assert.Equal(b.S.Conditions.All.Single().Match.When.Single(), s.Conditions.All.Single().Match.When.Single());
        Assert.Equal(b.Tester, s.Conditions.All.Single().SetBy);
        Assert.Equal(b.S.Requests.Keys, s.Requests.Keys);
        Assert.Equal(b.S.Pending["team"].Values, s.Pending["team"].Values);
        Assert.Equal(new[] { held.Seq }, s.Held.Keys);
        Assert.Equal(new[] { timer.Seq }, s.Timers.Keys);
        Assert.Equal(allowed, s.Keys[(a, "k")]);
        Assert.Equal((about.Seq, (long?)c), (b.S.Unread[c].Keys.Single(), store.Get(about.Seq)!.Message.About));
        Assert.Empty(s.Unread);   // what is about a consumer is never read back: it lived one run
    }

    [Fact]
    public void A_batch_that_cannot_be_written_writes_nothing()
    {
        var b = new Bench();
        b.Start();
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var again = new Changes();
        var fresh = b.All.Messages[0] with { Seq = 9_999 };
        again.Messages.Add(fresh);                 // written first
        again.Messages.Add(b.All.Messages[0]);     // then refused: its seq is taken
        again.Consumers.Add(new Consumer(99, b.Tester, Attrs.None, b.Now));
        Assert.ThrowsAny<Exception>(() => store.Commit(again));
        Assert.Null(store.Get(9_999));
        Assert.DoesNotContain(99, State.From(store.Load()).Consumers.Keys);
    }

    [Fact]
    public void A_timer_an_answer_released_is_still_released_once_the_record_is_read_back()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        var timer = b.Send(a, About(c, "note@1", "s") with { Due = b.Now.AddHours(1) });
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var s = State.From(store.Load());
        Core.Apply(s, Bench.Charter, FakeClock.Lease);
        var fired = Core.Step(s, new Command.Tick(), b.Now.AddHours(1)).Changes;
        Assert.Contains(fired.Decisions, d => d.Seq == timer.Seq && d.Outcome == "fired");   // not asked again once read back, as after a batch the record refused
    }

    [Fact]
    public void One_record_has_one_kernel()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            using var first = new SqliteStore(path);
            Assert.ThrowsAny<Exception>(() => new SqliteStore(path));
        }
        finally
        {
            SqliteConnectionCleanup();
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    static void SqliteConnectionCleanup() => Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

    [Fact]
    public void The_record_outlives_its_process_on_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            var b = new Bench();
            var a = b.Start();
            using (var store = new SqliteStore(path)) store.Commit(b.All);
            using (var store = new SqliteStore(path)) Assert.Equal(b.Tester, State.From(store.Load()).Consumers[a].Parent);
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }
}
