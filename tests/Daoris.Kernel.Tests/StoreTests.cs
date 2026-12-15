using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class StoreTests
{
    [Fact]
    public void A_watch_sees_the_end_and_late_reply_in_the_same_order_live_and_on_replay()
    {
        var b = new Bench();
        var observer = b.Start();
        b.Policy(Rule(Effect.Allow, Kinds.Withdraw));
        string[] kinds = ["kernel.request.closed", "kernel.request.late"];
        b.Group("watch", kinds, watches: true);
        b.Join("watch", observer);
        var held = b.Send(observer, Broadcast("work"));
        var ask = b.Asks.Single().Seq;
        var taken = b.Take(b.Tester, ask);
        Assert.Equal(Verdict.Admitted, b.Send(observer, Verb(Kinds.Withdraw, new { seq = held.Seq })).Verdict);
        var late = b.Ack(b.Tester, taken, Said("once"));
        var live = b.Waiting("watch").ToArray();
        Assert.Equal(2, live.Length);
        b.WithRecord(store =>
        {
            Assert.Equal(live, store.Broadcasts(0, b.S.LastPos).Where(r => kinds.Contains(r.Kind)).Select(r => r.Seq));
            Assert.Equal(store.Ending(ask)!.Word, store.Get(live[0])!.Message.Body);
            Assert.Equal(late.Seq.ToString(), store.Get(live[1])!.Message.Body);
            Assert.All(live, seq => Assert.Equal(ask, store.Get(seq)!.Message.Re));
        });
    }

    [Fact]
    public void What_the_core_changed_reads_back_as_the_same_state()
    {
        var b = new Bench();
        var (a, c) = (b.Start(), b.Start());
        b.SetAttrs(c, new { roles = new[] { "reviewer" } });
        b.Group("team", ["note@*"], limit: 3);
        b.Group("window", ["note@*"], watches: true);
        b.Join("team", c);
        b.Policy(Rule(Effect.Ask, "note@1", new Test("msg.subject", Op.Eq, Value.Of("s2"))),   // first, so its id is no consumer's
            Rule(Effect.Allow, "note@1", new Test("msg.cmd", Op.Glob, Value.Of("git status*"))));
        var git = Attrs.None.With("cmd", "git status");
        var released = b.Send(a, About(c, "note@1", "s0") with { Due = b.Now.AddHours(1) }).Seq;
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");   // scheduled, what its ask approved kept
        var allowed = b.Send(a, Broadcast("note@1", "s1") with { Attrs = git, Key = "k" });
        var held = b.Send(a, Broadcast("note@1", "s2"));
        var timer = b.Send(a, About(c, "note@1", "s3") with { Attrs = git, Due = b.Now.AddHours(1) });
        b.Send(a, About(c, "note@1", "s4") with { Attrs = git });
        var taken = b.Send(a, Broadcast("note@1", "s5") with { Attrs = git });
        var ended = b.Send(b.Tester, Broadcast("note@1", "s6") with { Request = true, Deadline = b.Now.AddHours(1) }).Seq;
        b.Step(new Command.GiveBack(c, b.Take(c, allowed.Seq), b.Now.AddMinutes(1)));
        b.Take(c, taken.Seq);   // taking what is about c on the way
        b.Take(c, ended);
        b.Send(b.Tester, Verb(Kinds.Withdraw, new { seq = ended }));   // its request ended, its take holds on until its taker settles it
        var about = b.Send(a, About(c, "note@1", "s7") with { Attrs = git });

        using var store = new SqliteStore(":memory:");
        store.Commit(b.All);
        var s = State.From(store.Load());

        Assert.Equal((b.S.LastSeq, b.S.LastConsumer, b.S.LastPos, b.S.LastTake), (s.LastSeq, s.LastConsumer, s.LastPos, s.LastTake));
        Assert.Equal(b.S.Consumers.Values.OrderBy(x => x.Id), s.Consumers.Values.OrderBy(x => x.Id));
        static IEnumerable<string> Shown(State state) => state.Groups.Values.OrderBy(g => g.Name).Select(g => $"{g.Name} {string.Join(",", g.Kinds)} {g.Watches} {g.Limit} {g.Lease} {g.Cursor}");
        Assert.Equal(Shown(b.S), Shown(s));
        static IEnumerable<(long, Effect, long?, Test)> RulesOf(State state) => state.Conditions.All.Select(r => (r.Id, r.Effect, r.SetBy, r.Match.When.Single()));
        Assert.Equal(RulesOf(b.S), RulesOf(s));
        static IEnumerable<string> RequestsOf(State state) =>
            state.Requests.Values.OrderBy(r => r.Seq).Select(r => $"{r.Seq} {r.Maker} {string.Join(",", r.Asking)} {string.Join(",", r.Lacking)}");
        Assert.Equal(RequestsOf(b.S), RequestsOf(s));   // the held message's ask with the rule it asked at its level, read back
        static IEnumerable<(Reading, KeyValuePair<long, Row>[])> Groups(State state) =>
            state.Readings.Where(l => l.Key.Group is not null).OrderBy(l => l.Key.Group).Select(l => (l.Key, l.Value.ToArray()));
        Assert.Equal(Groups(b.S), Groups(s));   // what a group gave back read back, and what it has not taken rebuilt after its cursor
        Assert.Equal(b.S.Takes.Values.Where(t => t.Group == "team").OrderBy(t => t.Receipt), s.Takes.Values.OrderBy(t => t.Receipt));
        Assert.Equal(new[] { held.Seq }, s.Held.Keys);
        Assert.Equal([released, timer.Seq], s.Timers.Keys.Order());
        Assert.Equal(allowed, store.Find("k"));
        Assert.Equal((about.Seq, (long?)c), (b.Unread(c).Single(), store.Get(about.Seq)!.Message.About));
        Assert.Empty(s.Rows(new Reading(null, c)));   // unread rows about one consumer live one run
        Core.Apply(s, Bench.Charter, FakeClock.Lease);
        var fired = Core.Step(s, new Command.Tick(), b.Now.AddHours(1)).Changes.Decisions;
        Assert.Contains(fired, d => d.Seq == released && d.Outcome == "fired");   // what its ask approved read back: not asked again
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
}
