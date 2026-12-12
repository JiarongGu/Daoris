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
        b.Group("team", ["note@*"], limit: 3);
        b.Group("window", ["note@*"], watches: true);
        b.Join("team", c);
        b.Policy(Rule(Effect.Allow, "note@1", new Test("msg.cmd", Op.Glob, Value.Of("git status*"))));
        var git = Attrs.None.With("cmd", "git status");
        var allowed = b.Send(a, Broadcast("note@1", "s1") with { Attrs = git, Key = "k" });
        var held = b.Send(a, Broadcast("note@1", "s2"));
        var timer = b.Send(a, About(c, "note@1", "s3") with { Attrs = git, Due = b.Now.AddHours(1) });
        b.Send(a, About(c, "note@1", "s4") with { Attrs = git });
        var taken = b.Send(a, Broadcast("note@1", "s5") with { Attrs = git });
        var ended = b.Send(b.Tester, Broadcast("note@1", "s6") with { Request = true, Deadline = b.Now.AddHours(1) }).Seq;
        b.Step(new Command.GiveBack(c, b.Take(c, allowed.Seq), b.Now.AddMinutes(1)));
        var receipt = b.Take(c, taken.Seq);   // taking what is about c on the way, in memory only
        var working = b.Take(c, ended);
        b.Send(b.Tester, Verb(Kinds.Withdraw, new { seq = ended }));   // its request ended, its take holds on until its taker settles it
        var about = b.Send(a, About(c, "note@1", "s7") with { Attrs = git });

        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var s = State.From(store.Load());

        Assert.Equal((b.S.LastSeq, b.S.LastConsumer, b.S.LastPos, b.S.LastTake), (s.LastSeq, s.LastConsumer, s.LastPos, s.LastTake));
        Assert.Equal(b.S.Consumers.Values.OrderBy(x => x.Id), s.Consumers.Values.OrderBy(x => x.Id));
        static IEnumerable<string> Shown(State state) => state.Groups.Values.OrderBy(g => g.Name).Select(g => $"{g.Name} {string.Join(",", g.Kinds)} {g.Watches} {g.Limit} {g.Lease} {g.Cursor}");
        Assert.Equal(Shown(b.S), Shown(s));
        Assert.Equal(b.S.Conditions.All.Single().Match.When.Single(), s.Conditions.All.Single().Match.When.Single());
        Assert.Equal(b.Tester, s.Conditions.All.Single().SetBy);
        Assert.Equal(b.S.Requests.Keys, s.Requests.Keys);
        static IEnumerable<(Reading, KeyValuePair<long, Row>[])> Groups(State state) =>
            state.Lanes.Where(l => l.Key.Group is not null).OrderBy(l => l.Key.Group).Select(l => (l.Key, l.Value.ToArray()));
        Assert.Equal(Groups(b.S), Groups(s));   // what a group gave back read back, and what it has not taken rebuilt after its cursor
        Assert.Equal([receipt, working], s.Takes.Keys.Order());   // a group's takes read back, the one of a request that ended among them
        Assert.Equal(new[] { held.Seq }, s.Held.Keys);
        Assert.Equal(new[] { timer.Seq }, s.Timers.Keys);
        Assert.Equal(allowed, s.Keys[(a, "k")]);
        Assert.Equal((about.Seq, (long?)c), (b.Unread(c).Single(), store.Get(about.Seq)!.Message.About));
        Assert.Empty(s.Lane(new Reading(null, c)));   // what is about a consumer is never read back, taken or not: it lived one run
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
