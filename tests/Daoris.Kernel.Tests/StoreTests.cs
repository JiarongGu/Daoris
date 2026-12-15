using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class StoreTests
{
    [Fact]
    public void A_linked_tail_follows_endings_per_subject_and_only_wakes_for_its_requests()
    {
        using var store = new SqliteStore(":memory:");
        var publisher = Attrs.None.With("member", "reader");
        var selection = new RequestSelection(publisher, "ask@1", "answer@1", "$.group", Tail: 2);
        var batch = new Changes();
        batch.Consumers.Add(new(2, null, publisher, default));
        batch.Messages.Add(new(1, 7, default, new("publish", "work")));
        batch.Messages.Add(new(2, null, default, new(Kinds.Ask, "work") { Request = true, Re = 1 }));
        for (int i = 3; i < 9; ++i)
        {
            batch.Messages.Add(new(i, 2, default, new("ask@1", "work") { Re = 2, Request = true,
                Body = i == 4 ? """{"group":"other"}""" : "{}" }));
            batch.Decisions.Add(new(i, default, "allowed", []));
            if (i > 3 && i < 8) batch.Closed.Add(i, new(i, null, Kinds.Interrupted, null, null));
        }
        store.Commit(batch);
        var reader = store.History.Follow(selection);
        var (_, signal) = reader.Read();
        var (_, other) = store.History.Follow(selection with { Kind = "different@1" }).Read();
        store.Commit(new Changes { Closed = { [9] = new(9, null, Kinds.Ended, null, null) } });
        Assert.False(signal.IsCompleted);
        store.Commit(new Changes { Closed = { [3] = new(3, null, Kinds.Interrupted, null, null) } });
        Assert.True(signal.IsCompleted);
        Assert.False(other.IsCompleted);
        Assert.Equal([3L, 7, 4, 8], reader.Read().Links.Select(l => l.Seq));
        // A new request can end between reads without ever reaching a taker.
        var wake = reader.Read().Changed;
        var later = new Changes();
        later.Messages.Add(batch.Messages.Last() with { Seq = 10 });
        later.Decisions.Add(new(10, default, "allowed", []));
        later.Closed.Add(10, new(10, null, Kinds.Ended, null, null));
        store.Commit(later);
        Assert.True(wake.IsCompleted);
        Assert.Equal([10L, 3, 4, 8], reader.Read().Links.Select(l => l.Seq));
        Assert.False(other.IsCompleted);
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
